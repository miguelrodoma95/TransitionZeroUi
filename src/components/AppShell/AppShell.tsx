import { mergeClasses } from "@fluentui/react-components";
import { Bookmark, Compass, Flag, LogOut, MapPin } from "lucide-react";
import type { ReactNode } from "react";
import { Link, useLocation } from "react-router-dom";
import type { AthleteProfile } from "../../types";
import { Brand } from "../Brand/Brand";
import { useAppShellStyles } from "./AppShell.styles";

const destinations = [
  { label: "Overview", to: "/", icon: Compass, section: "overview" },
  { label: "My Trips", to: "/trips", icon: MapPin, section: "trips" },
  { label: "Races", to: "/races", icon: Flag, section: "races" },
  { label: "Race Tracker", to: "/tracker", icon: Bookmark, section: "tracker" },
] as const;

export function AppShell({ profile, onSignOut, children }: {
  profile: AthleteProfile;
  onSignOut: () => void;
  children: ReactNode;
}) {
  const styles = useAppShellStyles();
  const { pathname } = useLocation();
  const active = pathname === "/profile" ? null
    : pathname === "/trips" || pathname.startsWith("/trips/") ? "trips"
    : pathname === "/races" || pathname.startsWith("/races/") ? "races"
    : pathname === "/tracker" || pathname.startsWith("/tracker/") ? "tracker" : "overview";
  const displayName = profile.displayName || profile.email.split("@")[0].split(/[._-]/)[0];

  const navigation = (mobile: boolean) => <nav className={mobile ? styles.mobileNav : styles.desktopNav} aria-label="Main navigation">
    {destinations.map(({ label, to, icon: Icon, section }) => <Link key={to} to={to}
      className={mergeClasses(mobile ? styles.mobileLink : styles.navLink, active === section && styles.active)}
      aria-current={active === section ? "page" : undefined}>
      {mobile && <Icon size={19} aria-hidden="true" />}<span>{label}</span>
    </Link>)}
  </nav>;

  return <div className={styles.shell}>
    <header className={styles.header}>
      <Brand inverse />
      {navigation(false)}
      <div className={styles.account}>
        <Link to="/profile" className={styles.name} title={displayName}
          aria-current={pathname === "/profile" ? "page" : undefined}>{displayName}</Link>
        <button type="button" className={styles.signOut} onClick={onSignOut}><LogOut size={15} aria-hidden="true" /> Sign out</button>
      </div>
    </header>
    <div className={styles.content}>{children}</div>
    {navigation(true)}
  </div>;
}
