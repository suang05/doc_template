export interface BackendJwtPayload {
  sub: string;
  email: string;
  name?: string;
  system_role?: string;
  auth_channel?: string;
  exp: number;
}

export function decodeBackendJwt(token: string): BackendJwtPayload | null {
  try {
    const part = token.split('.')[1];
    if (!part) return null;
    const normalized = part.replace(/-/g, '+').replace(/_/g, '/');
    const json = Buffer.from(normalized, 'base64').toString('utf-8');
    const parsed = JSON.parse(json) as Partial<BackendJwtPayload>;
    if (typeof parsed.sub !== 'string' || typeof parsed.exp !== 'number') {
      return null;
    }
    return {
      sub: parsed.sub,
      email: typeof parsed.email === 'string' ? parsed.email : '',
      name: typeof parsed.name === 'string' ? parsed.name : undefined,
      system_role: typeof parsed.system_role === 'string' ? parsed.system_role : undefined,
      auth_channel: typeof parsed.auth_channel === 'string' ? parsed.auth_channel : undefined,
      exp: parsed.exp,
    };
  } catch {
    return null;
  }
}

const TOKEN_REFRESH_THRESHOLD_SEC = 60;

export function shouldRefreshBackendToken(
  backendTokenExp: number,
  trigger?: string,
  nowMs: number = Date.now(),
): boolean {
  return trigger === 'update' || nowMs >= (backendTokenExp - TOKEN_REFRESH_THRESHOLD_SEC) * 1000;
}
