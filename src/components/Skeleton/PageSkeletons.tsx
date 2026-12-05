import type { ReactNode } from "react";
import { useDashboardStyles } from "../Dashboard/Dashboard.styles";
import { useProfilePageStyles } from "../ProfilePage/ProfilePage.styles";
import { useRaceTrackerStyles } from "../RaceTracker/RaceTracker.styles";
import { useMyTripsStyles } from "../Trip/MyTrips.styles";
import { useTripStyles } from "../Trip/Trip.styles";
import { Skeleton, SkeletonChips, SkeletonRegion } from "./Skeleton";

const gap = (marginBottom: number) => ({ marginBottom });

function PageHead({ subtitleHeight = 26 }: { subtitleHeight?: number }) {
  return <>
    <Skeleton width={150} height={14} style={gap(12)} />
    <Skeleton width="55%" height={53} radius={8} style={gap(12)} />
    <Skeleton width="70%" height={subtitleHeight} style={gap(32)} />
  </>;
}

export function DashboardSkeleton() {
  const styles = useDashboardStyles();
  return <div className={styles.page}><SkeletonRegion label="Loading your overview..." className={styles.content}>
    <PageHead />
    <Skeleton height={236} radius={10} />
    <section className={styles.section}>
      <Skeleton width={160} height={24} style={gap(14)} />
      <div className={styles.cards}>{[0, 1].map((key) => <div key={key} className={styles.card} style={{ height: 176 }}>
        <Skeleton width="60%" height={21} style={gap(12)} />
        <Skeleton width="45%" height={14} style={gap(16)} />
        <Skeleton width="80%" height={14} />
      </div>)}</div>
    </section>
    <section className={styles.section}>
      <Skeleton width={120} height={24} style={gap(14)} />
      <ul className={styles.deadlines}>{[0, 1].map((key) => <li key={key}>
        <div style={{ display: "flex", alignItems: "center", gap: 12, padding: "16px 20px", height: 52, boxSizing: "border-box" }}>
          <Skeleton width={100} height={14} /><Skeleton width="40%" height={14} />
        </div>
      </li>)}</ul>
    </section>
  </SkeletonRegion></div>;
}

export function ProfileSkeleton() {
  const styles = useProfilePageStyles();
  const field = (key: string) => <div key={key} className={styles.field}><Skeleton width={90} height={15} /><Skeleton height={44} radius={6} /></div>;
  return <SkeletonRegion label="Loading your profile..." className={styles.page}>
    <header className={styles.heading}>
      <Skeleton width={120} height={12} />
      <Skeleton width={220} height={38} radius={8} style={{ margin: "8px 0" }} />
      <Skeleton width="70%" height={22} />
    </header>
    <div className={styles.form}>
      {field("name")}{field("email")}
      <div><Skeleton width={130} height={15} style={gap(10)} /><SkeletonChips widths={[110, 140, 100, 160, 120]} /></div>
      {field("airport")}
      <div className={styles.saveRow}><Skeleton width={128} height={44} radius={6} /></div>
    </div>
    <Skeleton height={200} radius={10} style={{ marginTop: 36 }} />
  </SkeletonRegion>;
}

export function TripListSkeleton({ count = 3 }: { count?: number }) {
  const styles = useMyTripsStyles();
  return <SkeletonRegion label="Loading your trips..." className={styles.list}>
    {Array.from({ length: count }, (_, key) => <div key={key} className={styles.row} style={{ minHeight: 124, boxSizing: "border-box" }}>
      <div style={{ flex: 1, display: "grid", gap: 8 }}>
        <Skeleton width="40%" height={21} /><Skeleton width="55%" height={16} /><Skeleton width="30%" height={16} />
        <Skeleton width={90} height={24} radius={999} />
      </div>
      <Skeleton width={110} height={24} radius={999} />
    </div>)}
  </SkeletonRegion>;
}

export function TrackerRowSkeleton({ count = 3 }: { count?: number }) {
  const styles = useRaceTrackerStyles();
  return <SkeletonRegion label="Loading your tracker..." className={styles.list}>
    {Array.from({ length: count }, (_, key) => <div key={key} className={styles.row} style={{ minHeight: 112, boxSizing: "border-box" }}>
      <div className={styles.rowMain}>
        <div style={{ display: "grid", gap: 10, flex: 1 }}>
          <Skeleton width="35%" height={20} /><Skeleton width="25%" height={14} /><Skeleton width="45%" height={14} />
        </div>
        <Skeleton width={150} height={44} radius={6} />
      </div>
    </div>)}
  </SkeletonRegion>;
}

function ContentFrame({ pageClass, contentClass, children }: { pageClass: string; contentClass: string; children: ReactNode }) {
  return <div className={pageClass}><main className={contentClass}>{children}</main></div>;
}

export function TripsPageSkeleton() {
  const styles = useMyTripsStyles();
  return <ContentFrame pageClass={styles.page} contentClass={styles.content}>
    <Skeleton width={120} height={14} style={{ marginBottom: 36 }} />
    <PageHead />
    <Skeleton width={280} height={46} radius={8} />
    <TripListSkeleton />
  </ContentFrame>;
}

export function TrackerPageSkeleton() {
  const styles = useRaceTrackerStyles();
  return <ContentFrame pageClass={styles.page} contentClass={styles.content}>
    <PageHead subtitleHeight={52} />
    <TrackerRowSkeleton />
  </ContentFrame>;
}

export function TripDetailPageSkeleton() {
  const styles = useTripStyles();
  return <ContentFrame pageClass={styles.page} contentClass={styles.content}>
    <Skeleton width={120} height={14} style={{ marginBottom: 36 }} />
    <TripDetailSkeleton />
  </ContentFrame>;
}

export function TripDetailSkeleton() {
  const styles = useTripStyles();
  return <SkeletonRegion label="Loading your trip...">
    <Skeleton width={110} height={14} style={gap(12)} />
    <Skeleton width="50%" height={53} radius={8} style={{ margin: "12px 0" }} />
    <Skeleton width="65%" height={26} style={gap(34)} />
    <div className={styles.tabs} style={{ paddingBottom: 12, gap: 28 }}>{[70, 90, 80, 60].map((width) => <Skeleton key={width} width={width} height={20} />)}</div>
    <div className={styles.panel} style={{ marginTop: 24, display: "grid", gap: 14 }}>
      <Skeleton width="30%" height={20} /><Skeleton height={14} /><Skeleton width="85%" height={14} /><Skeleton width="60%" height={14} />
    </div>
  </SkeletonRegion>;
}
