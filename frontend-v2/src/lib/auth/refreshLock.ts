export interface RefreshLockEntry<T> {
  result: T;
  expiresAtMs: number;
}

/**
 * Pluggable single-flight coordination contract for refresh token rotation.
 * Default implementation uses an in-process Map; multi-replica deployments can
 * swap in a Redis-backed implementation keyed on `smk:auth:refresh:{familyId}`.
 */
export interface IRefreshLock<T> {
  execute(key: string, replayGraceMs: number, task: () => Promise<T>): Promise<T>;
  clear(): void;
}

export class InMemoryRefreshLock<T> implements IRefreshLock<T> {
  private readonly inFlight = new Map<string, Promise<T>>();
  private readonly recent = new Map<string, RefreshLockEntry<T>>();

  async execute(key: string, replayGraceMs: number, task: () => Promise<T>): Promise<T> {
    const nowMs = Date.now();
    const cached = this.recent.get(key);
    if (cached && cached.expiresAtMs > nowMs) {
      return cached.result;
    }
    if (cached) {
      this.recent.delete(key);
    }

    const existing = this.inFlight.get(key);
    if (existing) {
      return existing;
    }

    const promise = (async () => {
      const result = await task();
      if (replayGraceMs > 0) {
        if (this.recent.size > 500) {
          const oldestKey = this.recent.keys().next().value;
          if (oldestKey !== undefined) {
            this.recent.delete(oldestKey);
          }
        }
        this.recent.set(key, { result, expiresAtMs: Date.now() + replayGraceMs });
      }
      return result;
    })();

    this.inFlight.set(key, promise);
    try {
      return await promise;
    } finally {
      this.inFlight.delete(key);
    }
  }

  clear(): void {
    this.inFlight.clear();
    this.recent.clear();
  }
}
