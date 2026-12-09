import type { PreviewDocumentRequest, TemplateDto, TemplateVersionDto } from '@/lib/api/types';

export const STARTER_HTML = `<!doctype html>
<html lang="th">
<head><meta charset="utf-8" /><style>body{font-family:'TH Sarabun New',sans-serif;letter-spacing:normal;padding:24px;}</style></head>
<body>
  <h1>ใบแจ้งหนี้ / Invoice</h1>
  <p>ลูกค้า: {{ customerName }}</p>
</body>
</html>`;

export const DEFAULT_VARIABLES_JSON = '{\n  "customerName": "บริษัท สัมมากร จำกัด (มหาชน)"\n}';

export function buildStudioPreviewRequest(
  isHtmlTemplate: boolean,
  htmlBuffer: string,
  variablesBuffer: string,
  template: TemplateDto | null,
  latestVersion: TemplateVersionDto | null,
): PreviewDocumentRequest | null {
  let parsedVars: Record<string, unknown> = {};
  try {
    parsedVars = variablesBuffer.trim()
      ? (JSON.parse(variablesBuffer) as Record<string, unknown>)
      : {};
  } catch {
    return null;
  }

  if (isHtmlTemplate) {
    return {
      inlineTemplateContent: htmlBuffer,
      inlineTemplateFormat: 'Html',
      outputFormat: 'Pdf',
      variables: parsedVars,
    };
  }

  if (!template) return null;
  return {
    templateSlug: template.slug,
    templateVersionNumber:
      latestVersion?.versionNumber ?? template.publishedVersionNumber ?? undefined,
    outputFormat: 'Pdf',
    variables: parsedVars,
  };
}
