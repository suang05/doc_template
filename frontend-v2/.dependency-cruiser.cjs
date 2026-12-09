/** @type {import('dependency-cruiser').IConfiguration} */
module.exports = {
  forbidden: [
    {
      name: 'no-circular',
      severity: 'error',
      comment: 'Prevent circular module dependency graphs.',
      from: {},
      to: {
        circular: true,
      },
    },
    {
      name: 'ui-primitives-no-feature-or-context-imports',
      severity: 'error',
      comment:
        'Shared components/ui primitives must remain stateless/reusable and never depend on feature slices.',
      from: {
        path: '^src/components/ui/',
      },
      to: {
        path: '^src/features/',
      },
    },
    {
      name: 'lib-no-ui-or-feature-imports',
      severity: 'error',
      comment: 'Core src/lib utilities must never depend on UI components or feature slices.',
      from: {
        path: '^src/lib/',
      },
      to: {
        path: '^src/(components|features|contexts)/',
      },
    },
    {
      name: 'no-cross-feature-internal-imports',
      severity: 'error',
      comment:
        'Feature slices may only import another feature slice via its public barrel (index.ts).',
      from: {
        path: '^src/features/([^/]+)/',
      },
      to: {
        path: '^src/features/([^/]+)/.+',
        pathNot: ['^src/features/$1/', '^src/features/[^/]+/index\\.ts$'],
      },
    },
    {
      name: 'client-layers-no-server-bff-imports',
      severity: 'error',
      comment:
        'Client components, hooks, contexts, and feature slices must never import server-only BFF proxy or NextAuth server modules.',
      from: {
        path: '^src/(components|features|contexts|hooks)/',
      },
      to: {
        path: '^src/(auth\\.ts|lib/proxy/|lib/auth/refreshCoordinator\\.ts|lib/auth/refreshLock\\.ts)',
      },
    },
  ],
  options: {
    doNotFollow: {
      path: 'node_modules',
    },
    tsPreCompilationDeps: true,
    tsConfig: {
      fileName: 'tsconfig.json',
    },
    exclude: {
      path: '^(\\.next|node_modules|src/__tests__)',
    },
  },
};
