import { Blob as NodeBlob, File as NodeFile } from 'node:buffer';
import '@testing-library/jest-dom/vitest';
import { beforeAll } from 'vitest';

// Align FormData/Blob/File in jsdom with Node's native WHATWG Fetch realm so MSW + fetch
// multipart uploads never mix jsdom implementations with Node's built-in undici fetch.
beforeAll(async () => {
  if (typeof window !== 'undefined') {
    const probe = await new Response('', {
      headers: { 'content-type': 'application/x-www-form-urlencoded' },
    }).formData();
    const NativeFormData = probe.constructor as typeof FormData;
    for (const target of [globalThis, window] as const) {
      Object.defineProperty(target, 'FormData', {
        value: NativeFormData,
        configurable: true,
        writable: true,
      });
      Object.defineProperty(target, 'Blob', {
        value: NodeBlob,
        configurable: true,
        writable: true,
      });
      Object.defineProperty(target, 'File', {
        value: NodeFile,
        configurable: true,
        writable: true,
      });
    }
  }
});
