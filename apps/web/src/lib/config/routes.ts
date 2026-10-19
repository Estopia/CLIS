export const routes = [
  {
    id: 'dashboard',
    href: '/',
    title: 'Dashboard',
    description: 'Development overview of the laboratory workspace.',
  },
  {
    id: 'patients',
    href: '/patients',
    title: 'Patients',
    description: 'Patient administration is not implemented.',
  },
  {
    id: 'orders',
    href: '/orders',
    title: 'Orders',
    description: 'Laboratory ordering is not implemented.',
  },
  {
    id: 'specimens',
    href: '/specimens',
    title: 'Specimens',
    description: 'Specimen management is not implemented.',
  },
  {
    id: 'worklists',
    href: '/worklists',
    title: 'Worklists',
    description: 'Laboratory worklists are not implemented.',
  },
  {
    id: 'results',
    href: '/results',
    title: 'Results',
    description: 'Result management is not implemented.',
  },
  {
    id: 'validation',
    href: '/validation',
    title: 'Validation',
    description: 'Result validation is not implemented.',
  },
  {
    id: 'qualityControl',
    href: '/quality-control',
    title: 'Quality Control',
    description: 'Quality control is not implemented.',
  },
  {
    id: 'microbiology',
    href: '/microbiology',
    title: 'Microbiology',
    description: 'Microbiology workflows are not implemented.',
  },
  {
    id: 'bloodBank',
    href: '/blood-bank',
    title: 'Blood Bank',
    description: 'Blood bank workflows are not implemented.',
  },
  {
    id: 'analyzers',
    href: '/analyzers',
    title: 'Analyzers',
    description: 'Analyzer connections are not implemented.',
  },
  {
    id: 'inventory',
    href: '/inventory',
    title: 'Inventory',
    description: 'Inventory management is not implemented.',
  },
  {
    id: 'reports',
    href: '/reports',
    title: 'Reports',
    description: 'Laboratory reporting is not implemented.',
  },
  {
    id: 'analytics',
    href: '/analytics',
    title: 'Analytics',
    description: 'Laboratory analytics are not implemented.',
  },
  {
    id: 'administration',
    href: '/administration',
    title: 'Administration',
    description: 'Development access status and incomplete sign-in prerequisites.',
  },
] as const;

export type ModuleRoute = (typeof routes)[number];
export type ModuleId = ModuleRoute['id'];
