import fs from 'node:fs';
import path from 'node:path';
import { describe, expect, it } from 'vitest';

const SRC_ROOT = path.resolve(import.meta.dirname, '..');

function walkFiles(dir: string, predicate: (filePath: string) => boolean): string[] {
  const results: string[] = [];
  if (!fs.existsSync(dir)) return results;

  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const fullPath = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      results.push(...walkFiles(fullPath, predicate));
    } else if (predicate(fullPath)) {
      results.push(fullPath);
    }
  }
  return results;
}

function toRel(fullPath: string): string {
  return path.relative(SRC_ROOT, fullPath).replaceAll('\\', '/');
}

function isProductionTsFile(filePath: string): boolean {
  const rel = toRel(filePath);
  if (!/\.(ts|tsx)$/.test(rel)) return false;
  if (rel.startsWith('__tests__/')) return false;
  if (rel === 'lib/api/schema.d.ts') return false;
  return true;
}

describe('Frontend Architectural Firewall (9 Rules)', () => {
  const prodFiles = walkFiles(SRC_ROOT, isProductionTsFile);

  it('Rule 1: Every src/app/**/page.tsx and layout.tsx must remain a React Server Component (no "use client")', () => {
    const rscFiles = prodFiles.filter((file) =>
      /^app\/.*\/(page|layout)\.tsx$|^app\/(page|layout)\.tsx$/.test(toRel(file)),
    );
    const violations: string[] = [];

    for (const file of rscFiles) {
      const content = fs.readFileSync(file, 'utf8');
      if (/^\s*['"]use client['"]/.test(content)) {
        violations.push(toRel(file));
      }
    }

    expect(rscFiles.length).toBeGreaterThan(0);
    expect(violations).toEqual([]);
  });

  it('Rule 2: Zero retired legacy symbols (ProjectId, Project-Id, active-project, BreakGlass, NEXT_PUBLIC_API_URL)', () => {
    const legacyPattern =
      /\b(ProjectId|BreakGlass|BreakGlassAdmin|NEXT_PUBLIC_API_URL)\b|Project-Id|active-project/;
    const violations: string[] = [];

    for (const file of prodFiles) {
      const content = fs.readFileSync(file, 'utf8');
      const match = content.match(legacyPattern);
      if (match) {
        violations.push(`${toRel(file)} -> "${match[0]}"`);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 3: Zero lint/type/biome suppression directives in production source', () => {
    const suppressionPattern =
      /eslint-disable|@ts-expect-error|@ts-ignore|@ts-nocheck|biome-ignore/;
    const violations: string[] = [];

    for (const file of prodFiles) {
      const content = fs.readFileSync(file, 'utf8');
      const match = content.match(suppressionPattern);
      if (match) {
        violations.push(`${toRel(file)} -> "${match[0]}"`);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 4: Every non-generated production source file stays <= 300 LOC', () => {
    const violations: string[] = [];

    for (const file of prodFiles) {
      const lineCount = fs.readFileSync(file, 'utf8').split(/\r?\n/).length;
      if (lineCount > 300) {
        violations.push(`${toRel(file)} (${lineCount} lines)`);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 5: Zero direct http(s) fetch() calls outside BFF server modules', () => {
    const allowedPrefixes = ['app/api/', 'lib/proxy/', 'lib/auth/', 'auth.ts'];
    const directFetchPattern = /fetch\s*\(\s*[`'"]https?:\/\//;
    const violations: string[] = [];

    for (const file of prodFiles) {
      const rel = toRel(file);
      if (allowedPrefixes.some((prefix) => rel.startsWith(prefix))) continue;
      const content = fs.readFileSync(file, 'utf8');
      if (directFetchPattern.test(content)) {
        violations.push(rel);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 6: Data-Plane feature query hooks must scope queryKey with "tenant"', () => {
    const exemptSlices = new Set(['management', 'auth', 'settings']);
    const hookFiles = prodFiles.filter((file) => {
      const rel = toRel(file);
      const match = /^features\/([^/]+)\/hooks\/.+\.ts$/.exec(rel);
      return match !== null && match[1] !== undefined && !exemptSlices.has(match[1]);
    });
    const violations: string[] = [];

    for (const file of hookFiles) {
      const content = fs.readFileSync(file, 'utf8');
      if (!content.includes('useQuery(')) continue;
      if (!/['"]tenant['"]/.test(content)) {
        violations.push(toRel(file));
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 7: Zero hand-written backend DTO/Request/Result interfaces in src/features/**', () => {
    const featureFiles = prodFiles.filter((file) => toRel(file).startsWith('features/'));
    const dtoPattern = /\b(?:interface|type)\s+[A-Z][A-Za-z0-9]*(?:Dto|Request|Result)\b/;
    const violations: string[] = [];

    for (const file of featureFiles) {
      const content = fs.readFileSync(file, 'utf8');
      const match = content.match(dtoPattern);
      if (match) {
        violations.push(`${toRel(file)} -> "${match[0]}"`);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 8: Design system hygiene — zero hardcoded hex colors and zero rounded-full/lg/xl/2xl in components/features', () => {
    const uiFiles = prodFiles.filter((file) => {
      const rel = toRel(file);
      return rel.startsWith('components/') || rel.startsWith('features/');
    });
    const hexPattern = /#[0-9a-fA-F]{3,8}\b/;
    const radiusPattern = /\brounded-(?:full|lg|xl|2xl|3xl)\b/;
    const violations: string[] = [];

    for (const file of uiFiles) {
      const content = fs.readFileSync(file, 'utf8');
      const hexMatch = content.match(hexPattern);
      if (hexMatch) {
        violations.push(`${toRel(file)} -> hex "${hexMatch[0]}"`);
      }
      const radiusMatch = content.match(radiusPattern);
      if (radiusMatch) {
        violations.push(`${toRel(file)} -> radius "${radiusMatch[0]}"`);
      }
    }

    expect(violations).toEqual([]);
  });

  it('Rule 9: Strict <iframe> hygiene — sandbox="" on srcDoc and PDF iframes restricted to preview panels', () => {
    const allowedPdfIframeFiles = new Set([
      'components/ui/PdfPreviewPanel.tsx',
      'features/studio/components/StudioPreviewSection.tsx',
    ]);
    const checkTag = (rel: string, tag: string): string | null => {
      if (/allow-scripts/.test(tag) && /allow-same-origin/.test(tag)) {
        return `${rel} -> unsafe allow-scripts + allow-same-origin`;
      }
      if (/srcDoc=/.test(tag) && !/sandbox=/.test(tag)) {
        return `${rel} -> srcDoc iframe missing sandbox attribute`;
      }
      if (/src=/.test(tag) && !allowedPdfIframeFiles.has(rel)) {
        return `${rel} -> unapproved <iframe src=...> outside preview panels`;
      }
      return null;
    };

    const violations = prodFiles.flatMap((file) => {
      const rel = toRel(file);
      const tags = fs.readFileSync(file, 'utf8').match(/<iframe\b[^>]*>/g) ?? [];
      return tags.map((tag) => checkTag(rel, tag)).filter((v): v is string => v !== null);
    });

    expect(violations).toEqual([]);
  });
});
