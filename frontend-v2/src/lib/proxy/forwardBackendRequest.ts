import { type NextRequest, NextResponse } from 'next/server';
import type { JWT } from 'next-auth/jwt';
import { auth } from '@/auth';
import { shouldRefreshBackendToken } from '@/lib/auth/jwt';
import {
  applyRotatedTokens,
  attachSessionCookie,
  bffProblemJson,
  clearSessionCookies,
  getBackendInternalUrl,
  readSessionJwt,
  resolveCookieSecure,
  rotateBackendRefreshToken,
} from '@/lib/auth/refreshCoordinator';
import {
  buildUpstreamHeaders,
  copyUpstreamResponseHeaders,
  isAllowedProxyPath,
} from './proxyHeaders';

const MAX_REPLAYABLE_MULTIPART_BYTES = 2 * 1024 * 1024;

interface PreparedBody {
  buffer?: ArrayBuffer;
  stream?: ReadableStream<Uint8Array>;
  isReplayable: boolean;
}

interface NodeDuplexRequestInit extends RequestInit {
  duplex?: 'half';
}

async function prepareRequestBody(req: NextRequest): Promise<PreparedBody> {
  if (req.method === 'GET' || req.method === 'HEAD') {
    return { isReplayable: true };
  }

  const contentType = (req.headers.get('content-type') || '').toLowerCase();
  if (contentType.includes('multipart/form-data')) {
    const lengthHeader = req.headers.get('content-length');
    const parsedLength = lengthHeader ? Number.parseInt(lengthHeader, 10) : Number.NaN;
    if (
      Number.isFinite(parsedLength) &&
      parsedLength > 0 &&
      parsedLength <= MAX_REPLAYABLE_MULTIPART_BYTES
    ) {
      const ab = await req.arrayBuffer();
      return { buffer: ab.byteLength > 0 ? ab : undefined, isReplayable: true };
    }
    return { stream: req.body ?? undefined, isReplayable: false };
  }

  const ab = await req.arrayBuffer();
  return { buffer: ab.byteLength > 0 ? ab : undefined, isReplayable: true };
}

function dispatchBackendRequest(
  targetUrl: string,
  method: string,
  headers: Headers,
  preparedBody: PreparedBody,
): Promise<Response> {
  if (method === 'GET' || method === 'HEAD') {
    return fetch(targetUrl, { method, headers, redirect: 'manual' });
  }

  if (preparedBody.stream) {
    const streamInit: NodeDuplexRequestInit = {
      method,
      headers,
      body: preparedBody.stream,
      duplex: 'half',
      redirect: 'manual',
    };
    return fetch(targetUrl, streamInit);
  }

  const bodyBytes = preparedBody.buffer ? preparedBody.buffer.slice(0) : undefined;
  return fetch(targetUrl, { method, headers, body: bodyBytes, redirect: 'manual' });
}

function resolveUpstreamUrl(normalizedPath: string, search: string): string {
  const baseUrl = getBackendInternalUrl();
  if (normalizedPath.startsWith('health/')) {
    return `${baseUrl}/${normalizedPath}${search}`;
  }
  return `${baseUrl}/api/${normalizedPath}${search}`;
}

interface ProactiveRefreshOutcome {
  token: JWT | null;
  rotatedCookie: { cookieName: string; token: JWT } | null;
  failed: boolean;
}

async function tryProactiveRefresh(
  sessionJwt: { token: JWT; cookieName: string } | null,
): Promise<ProactiveRefreshOutcome> {
  const token = sessionJwt?.token ?? null;
  const needsRefresh =
    sessionJwt &&
    token?.refreshToken &&
    typeof token.backendTokenExp === 'number' &&
    shouldRefreshBackendToken(token.backendTokenExp);

  if (!needsRefresh || !token?.refreshToken) {
    return { token, rotatedCookie: null, failed: false };
  }

  try {
    const rotated = await rotateBackendRefreshToken(token.refreshToken);
    const updated = applyRotatedTokens(token, rotated);
    return {
      token: updated,
      rotatedCookie: { cookieName: sessionJwt.cookieName, token: updated },
      failed: false,
    };
  } catch {
    return { token, rotatedCookie: null, failed: true };
  }
}

export async function handleProxyRequest(
  req: NextRequest,
  pathSegments: string[],
): Promise<NextResponse> {
  if (!isAllowedProxyPath(pathSegments)) {
    return bffProblemJson(400, 'Bad Request', 'Unsupported proxy path', 'INVALID_PROXY_PATH');
  }

  const normalizedPath = pathSegments.join('/');
  const targetUrl = resolveUpstreamUrl(normalizedPath, req.nextUrl.search);

  const [session, sessionJwt, preparedBody] = await Promise.all([
    auth(),
    readSessionJwt(req),
    prepareRequestBody(req),
  ]);

  const proactive = await tryProactiveRefresh(sessionJwt);
  const currentToken = proactive.token;
  let rotatedCookie = proactive.rotatedCookie;
  let shouldClearCookies = proactive.failed;

  const accessToken = currentToken?.backendToken ?? session?.backendToken ?? null;
  const fallbackTenantId = currentToken?.tenantId ?? session?.user?.tenantId ?? null;
  const initialHeaders = buildUpstreamHeaders(req, accessToken, fallbackTenantId, normalizedPath);

  let backendResponse: Response;
  try {
    backendResponse = await dispatchBackendRequest(
      targetUrl,
      req.method,
      initialHeaders,
      preparedBody,
    );
  } catch {
    return bffProblemJson(
      502,
      'Backend Service Unavailable',
      'Cannot connect to backend service',
      'UPSTREAM_UNAVAILABLE',
    );
  }

  const canRetry401 =
    backendResponse.status === 401 &&
    preparedBody.isReplayable &&
    Boolean(sessionJwt) &&
    Boolean(currentToken?.refreshToken) &&
    !rotatedCookie;

  if (canRetry401 && sessionJwt && currentToken?.refreshToken) {
    try {
      const rotated = await rotateBackendRefreshToken(currentToken.refreshToken);
      const updatedToken = applyRotatedTokens(currentToken, rotated);
      rotatedCookie = { cookieName: sessionJwt.cookieName, token: updatedToken };
      const retryHeaders = buildUpstreamHeaders(
        req,
        rotated.accessToken,
        updatedToken.tenantId,
        normalizedPath,
      );
      await backendResponse.body?.cancel();
      backendResponse = await dispatchBackendRequest(
        targetUrl,
        req.method,
        retryHeaders,
        preparedBody,
      );
    } catch {
      shouldClearCookies = true;
    }
  }

  const nextRes = new NextResponse(backendResponse.body, {
    status: backendResponse.status,
    statusText: backendResponse.statusText,
    headers: copyUpstreamResponseHeaders(backendResponse.headers),
  });

  if (shouldClearCookies && backendResponse.status === 401) {
    clearSessionCookies(nextRes);
  } else if (rotatedCookie) {
    await attachSessionCookie(
      nextRes,
      rotatedCookie.cookieName,
      rotatedCookie.token,
      resolveCookieSecure(req),
    );
  }

  return nextRes;
}
