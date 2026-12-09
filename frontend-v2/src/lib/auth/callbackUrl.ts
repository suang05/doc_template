/**
 * Sanitizes a user-supplied post-login redirect target so Open Redirects
 * (`//evil.com`, `https://evil.com`, `/\evil.com`) are rejected cleanly.
 */
export function sanitizeCallbackUrl(raw: string | null | undefined, fallback = '/'): string {
  if (!raw) return fallback;
  const trimmed = raw.trim();
  if (!trimmed.startsWith('/')) return fallback;
  if (trimmed.startsWith('//') || trimmed.startsWith('/\\')) return fallback;
  if (/[\r\n]/.test(trimmed)) return fallback;
  return trimmed;
}
