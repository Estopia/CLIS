'use client';

import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { SideNavItems, SideNavLink } from '@carbon/react';
import {
  Analytics,
  Application,
  ChartLine,
  CheckmarkOutline,
  Dashboard,
  Document,
  DropPhoto,
  Group,
  InventoryManagement,
  List,
  Microscope,
  Settings,
  Task,
  TestTool,
} from '@carbon/icons-react';
import { routes, type ModuleId } from '@/lib/config/routes';

const icons = {
  dashboard: Dashboard,
  patients: Group,
  orders: Document,
  specimens: TestTool,
  worklists: List,
  results: ChartLine,
  validation: CheckmarkOutline,
  qualityControl: Task,
  microbiology: Microscope,
  bloodBank: DropPhoto,
  analyzers: Application,
  inventory: InventoryManagement,
  reports: Document,
  analytics: Analytics,
  administration: Settings,
} satisfies Record<ModuleId, typeof Dashboard>;

export function ModuleNavigation({ onNavigate }: { onNavigate: () => void }) {
  const pathname = usePathname();

  return (
    <SideNavItems>
      {routes.map((route) => (
        <SideNavLink
          key={route.id}
          as={Link}
          href={route.href}
          renderIcon={icons[route.id]}
          isActive={pathname === route.href}
          aria-current={pathname === route.href ? 'page' : undefined}
          onClick={onNavigate}
        >
          {route.title}
        </SideNavLink>
      ))}
    </SideNavItems>
  );
}
