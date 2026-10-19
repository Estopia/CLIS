'use client';

import Link from 'next/link';
import { useEffect, useRef, type ReactNode } from 'react';
import {
  Content,
  Header,
  HeaderContainer,
  HeaderMenuButton,
  HeaderName,
  SideNav,
  SkipToContent,
  Theme,
} from '@carbon/react';
import { ModuleNavigation } from '@/components/navigation/ModuleNavigation';
import styles from './ApplicationShell.module.scss';

function ShellFrame({
  children,
  isSideNavExpanded,
  onClickSideNavExpand,
}: {
  children: ReactNode;
  isSideNavExpanded: boolean;
  onClickSideNavExpand: () => void;
}) {
  const wasExpanded = useRef(false);

  useEffect(() => {
    if (wasExpanded.current && !isSideNavExpanded) {
      document.getElementById('navigation-toggle')?.focus();
    }
    wasExpanded.current = isSideNavExpanded;
  }, [isSideNavExpanded]);

  function closeNavigation() {
    if (!isSideNavExpanded) return;
    onClickSideNavExpand();
  }

  return (
    <>
      <Theme theme="g100">
        <Header aria-label="CLIS" className={styles.header}>
          <SkipToContent href="#main-content" />
          <HeaderMenuButton
            id="navigation-toggle"
            aria-label={isSideNavExpanded ? 'Close navigation' : 'Open navigation'}
            aria-controls="module-navigation"
            aria-expanded={isSideNavExpanded}
            isActive={isSideNavExpanded}
            onClick={onClickSideNavExpand}
          />
          <HeaderName
            as={Link}
            href="/"
            prefix=""
            className={styles.brand}
            onClick={closeNavigation}
          >
            <span className={styles.brandLabel}>
              <span className={styles.brandShort}>CLIS</span>{' '}
              <span className={styles.brandFull}>Cloud Laboratory Information System</span>
            </span>
          </HeaderName>
        </Header>
      </Theme>
      <SideNav
        id="module-navigation"
        aria-label="Modules"
        className={styles.navigation}
        expanded={isSideNavExpanded}
        onOverlayClick={closeNavigation}
      >
        <ModuleNavigation onNavigate={closeNavigation} />
      </SideNav>
      <Content id="main-content" tabIndex={-1} className={styles.content}>
        <div className={styles.contentInner}>
          <p className={styles.warning}>
            <strong>Early development. Not for clinical use.</strong> Static development state only.
            No live laboratory data.
          </p>
          {children}
        </div>
      </Content>
    </>
  );
}

export function ApplicationShell({ children }: { children: ReactNode }) {
  return <HeaderContainer render={ShellFrame}>{children}</HeaderContainer>;
}
