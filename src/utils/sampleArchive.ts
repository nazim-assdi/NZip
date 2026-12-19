import JSZip from 'jszip';

const EXECUTIVE_MEMO_MD = `# Q4 Financial & Operations Brief

Prepared by: Finance & Planning Desk
Period: October – December 2026
Classification: Internal Review

## Summary

Total consolidated revenue rose 18.4% quarter-over-quarter to $4.82M, driven by sustained enterprise renewals and disciplined regional cost management.

## Highlights

- **Recurring subscriptions**: $3.64M (75.5% of total revenue)
- **Operating margin**: 24.8%, up 210 basis points from Q3
- **Net retention**: 116% across multi-year agreements
- **Cash reserve**: $11.9M with zero short-term debt

## Next Quarter Priorities

1. Complete annual audit sign-off by February 14.
2. Finalize procurement schedules for APAC regional offices.
3. Publish revised customer SLA documentation in March.
`;

const REVENUE_CSV = `Region,Quarter,Recurring Revenue,Services Revenue,Operating Margin,Accounts
North America,Q4 2026,1820000,410000,26.4%,184
Europe,Q4 2026,1140000,295000,24.1%,129
Asia-Pacific,Q4 2026,680000,245000,22.8%,96
Latin America,Q4 2026,0,230000,19.5%,31
Total,Q4 2026,3640000,1180000,24.8%,440
`;

const METRICS_JSON = JSON.stringify(
  {
    fiscalPeriod: '2026-Q4',
    currency: 'USD',
    totals: {
      revenue: 4820000,
      operatingIncome: 1195360,
      marginPercent: 24.8,
      activeAccounts: 440,
    },
    quarterlyHistory: [
      { quarter: 'Q1 2026', revenue: 3490000 },
      { quarter: 'Q2 2026', revenue: 3810000 },
      { quarter: 'Q3 2026', revenue: 4070000 },
      { quarter: 'Q4 2026', revenue: 4820000 },
    ],
  },
  null,
  2
);

const CHART_SVG = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 440" width="800" height="440">
  <rect width="800" height="440" fill="#FFFFFF" />
  <rect x="0" y="0" width="800" height="440" fill="none" stroke="#E4E7EC" stroke-width="2" />
  <text x="56" y="62" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="22" font-weight="600" fill="#111827">Quarterly Revenue Progression (2026)</text>
  <text x="56" y="88" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="14" fill="#525B6B">Consolidated recurring and services revenue in USD millions</text>

  <line x1="72" y1="350" x2="740" y2="350" stroke="#CBD5E1" stroke-width="1.5" />
  <line x1="72" y1="290" x2="740" y2="290" stroke="#E2E8F0" stroke-width="1" stroke-dasharray="4 4" />
  <line x1="72" y1="230" x2="740" y2="230" stroke="#E2E8F0" stroke-width="1" stroke-dasharray="4 4" />
  <line x1="72" y1="170" x2="740" y2="170" stroke="#E2E8F0" stroke-width="1" stroke-dasharray="4 4" />

  <text x="58" y="354" text-anchor="end" font-family="JetBrains Mono, monospace" font-size="12" fill="#64748B">$0M</text>
  <text x="58" y="294" text-anchor="end" font-family="JetBrains Mono, monospace" font-size="12" fill="#64748B">$2M</text>
  <text x="58" y="234" text-anchor="end" font-family="JetBrains Mono, monospace" font-size="12" fill="#64748B">$3M</text>
  <text x="58" y="174" text-anchor="end" font-family="JetBrains Mono, monospace" font-size="12" fill="#64748B">$5M</text>

  <rect x="130" y="220" width="96" height="130" rx="4" fill="#94A3B8" />
  <text x="178" y="208" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="13" font-weight="500" fill="#334155">$3.49M</text>
  <text x="178" y="378" text-anchor="middle" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="13" font-weight="500" fill="#475569">Q1 2026</text>

  <rect x="282" y="204" width="96" height="146" rx="4" fill="#64748B" />
  <text x="330" y="192" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="13" font-weight="500" fill="#334155">$3.81M</text>
  <text x="330" y="378" text-anchor="middle" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="13" font-weight="500" fill="#475569">Q2 2026</text>

  <rect x="434" y="188" width="96" height="162" rx="4" fill="#475569" />
  <text x="482" y="176" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="13" font-weight="500" fill="#334155">$4.07M</text>
  <text x="482" y="378" text-anchor="middle" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="13" font-weight="500" fill="#475569">Q3 2026</text>

  <rect x="586" y="148" width="96" height="202" rx="4" fill="#1E3A5F" />
  <text x="634" y="136" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="13" font-weight="600" fill="#1E3A5F">$4.82M</text>
  <text x="634" y="378" text-anchor="middle" font-family="Plus Jakarta Sans, Arial, sans-serif" font-size="13" font-weight="600" fill="#111827">Q4 2026</text>
</svg>`;

const RELEASE_NOTES_TXT = `Package Manifest & Verification Notes
-------------------------------------
Archive: Q4_Financial_Brief.zip
Prepared: December 2026

Contents:
1. executive_memo.md            - High-level quarterly narrative
2. Reports/revenue_summary.csv  - Regional breakdown table
3. Reports/quarterly_chart.svg  - Revenue bar chart graphic
4. Data/metrics.json            - Structured summary payload
5. Appendices/release_notes.txt - This verification manifest

All files are generated locally inside your browser session to
demonstrate instant browsing, preview, checksum, and extraction.
`;

/**
 * Generates a real in-memory ZIP archive so users can immediately explore
 * folder browsing, live CSV/Markdown/JSON/SVG previews, SHA-256 verification,
 * and selective extraction with zero external network calls.
 */
export async function buildSampleArchive(): Promise<{ fileName: string; buffer: ArrayBuffer }> {
  const zip = new JSZip();
  const baseDate = new Date('2026-12-18T14:30:00Z');

  zip.file('executive_memo.md', EXECUTIVE_MEMO_MD, { date: baseDate, compression: 'DEFLATE' });
  zip.file('Reports/revenue_summary.csv', REVENUE_CSV, {
    date: new Date('2026-12-17T11:15:00Z'),
    compression: 'DEFLATE',
  });
  zip.file('Reports/quarterly_chart.svg', CHART_SVG, {
    date: new Date('2026-12-18T09:40:00Z'),
    compression: 'DEFLATE',
  });
  zip.file('Data/metrics.json', METRICS_JSON, {
    date: new Date('2026-12-16T17:05:00Z'),
    compression: 'DEFLATE',
  });
  zip.file('Appendices/release_notes.txt', RELEASE_NOTES_TXT, {
    date: new Date('2026-12-18T14:32:00Z'),
    compression: 'DEFLATE',
  });

  const buffer = await zip.generateAsync({
    type: 'arraybuffer',
    compression: 'DEFLATE',
    compressionOptions: { level: 6 },
  });

  return {
    fileName: 'Q4_Financial_Brief.zip',
    buffer,
  };
}
