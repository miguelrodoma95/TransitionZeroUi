import { useEffect, useState } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { ArrowRight } from "lucide-react";
import { Link } from "react-router-dom";
import { getDashboard } from "../../services/dashboardService";
import type { DashboardData } from "../../services/dashboardService";
import { formatRaceDate, formatResultsDate } from "../../services/raceDates";
import { getTrackerEntries, TRACKER_STATUS_LABELS } from "../../services/trackerService";
import type { TrackerEntry } from "../../services/trackerService";
import { nextTrackerEvent, orderTrackerEntries } from "../../services/trackerOrder";
import type { Trip } from "../../services/tripsService";
import type { AthleteProfile } from "../../types";
import { DashboardEmptyState } from "../DashboardEmptyState/DashboardEmptyState";
import { DashboardSkeleton } from "../Skeleton/PageSkeletons";
import { useMyTripsStyles } from "../Trip/MyTrips.styles";
import { daysUntil, formatCountdown, localToday, unannouncedTripDate } from "../Trip/tripDates";
import { useDashboardStyles } from "./Dashboard.styles";

interface DashboardProps {
  profile: AthleteProfile;
  onPlanRace: () => void;
}

export function Dashboard({ profile, onPlanRace }: DashboardProps) {
  const styles = useDashboardStyles();
  const tripStyles = useMyTripsStyles();
  const [data, setData] = useState<DashboardData | null>(null);
  const [trackerEntries, setTrackerEntries] = useState<TrackerEntry[]>([]);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setData(null);
    setError("");
    getDashboard(controller.signal).then(async (value) => {
      const entries = value.tracker ? await getTrackerEntries(controller.signal) : [];
      if (!controller.signal.aborted) { setTrackerEntries(entries); setData(value); }
    }).catch(() => {
      if (!controller.signal.aborted) setError("We couldn't load your overview. Please try again.");
    });
    return () => controller.abort();
  }, [retry]);

  if (error) return <main className={styles.content} role="alert"><p>{error}</p><button className={styles.retry} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></main>;
  if (!data) return <DashboardSkeleton />;
  const tracker = trackerEntries.length > 0 && <TrackerCard entries={trackerEntries} />;
  if (!data.nextTrip) return <DashboardEmptyState profile={profile} onPlanRace={onPlanRace}>{tracker}</DashboardEmptyState>;

  const trip = data.nextTrip;
  const today = localToday();
  const days = trip.raceStartDate ? daysUntil(trip.raceStartDate, today) : null;
  const countdown = days === null ? null : days === 0 ? "Today" : days === 1 ? "Tomorrow" : days < 0
    ? `${-days} ${days === -1 ? "day" : "days"} ago` : `in ${days} days`;
  const greetingName = profile.displayName || profile.email.split("@")[0].split(/[._-]/)[0];

  return <div className={styles.page}><main className={styles.content}>
    <p className={styles.eyebrow}>YOUR RACE TRAVEL, IN RHYTHM</p>
    <h1 className={styles.title}>Good to have you, <em>{greetingName}.</em></h1>
    <p className={styles.subtitle}>A little less logistics. A lot more looking forward.</p>
    <section className={styles.hero} aria-labelledby="next-race-heading">
      <p className={styles.heroKicker}>NEXT RACE</p>
      <h2 id="next-race-heading">{trip.raceName}</h2>
      <p>{location(trip)}</p>
      <p>{dateLine(trip)}</p>
      <div className={styles.heroChips}><StatusChip trip={trip} />{countdown !== null && <span className={styles.countdown}>{countdown}</span>}</div>
      <Link className={styles.heroLink} to={tripLink(trip.id)}>Open trip <ArrowRight size={16} aria-hidden="true" /></Link>
    </section>
    {data.upcomingTrips.length > 0 && <section className={styles.section}>
      <h2>Upcoming trips</h2>
      <div className={styles.cards}>{data.upcomingTrips.map((upcoming) => {
        const remainingDays = upcoming.raceStartDate ? daysUntil(upcoming.raceStartDate, today) : null;
        return <Link className={styles.card} key={upcoming.id} to={tripLink(upcoming.id)}>
          <h3>{upcoming.raceName}</h3><p>{location(upcoming)}</p>
          <div className={styles.cardDate}><p>{dateLine(upcoming)}</p>
            {remainingDays !== null && remainingDays >= 0 && <span className={mergeClasses(tripStyles.chip, tripStyles.countdown)}>{formatCountdown(remainingDays)}</span>}
          </div>
          <StatusChip trip={upcoming} />
        </Link>;
      })}</div>
    </section>}
    {data.comingUp.length > 0 && <section className={styles.section}>
      <h2>Coming Up</h2>
      <ul className={styles.deadlines}>{data.comingUp.map((deadline, index) =>
        <li key={`${deadline.tripId}-${deadline.kind}-${deadline.date}-${index}`}><Link to={tripLink(deadline.tripId)}>
          <time dateTime={deadline.date}>{formatRaceDate(deadline.date, null)}</time><span>{deadline.label}</span><ArrowRight size={16} aria-hidden="true" />
        </Link></li>)}</ul>
    </section>}
    {tracker}
  </main></div>;
}

function tripLink(id: string) { return `/trips/${encodeURIComponent(id)}`; }
function location(trip: Trip) { return [trip.city, trip.country].filter(Boolean).join(", "); }
function dateLine(trip: Trip) { return trip.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : unannouncedTripDate(trip); }

function StatusChip({ trip }: { trip: Trip }) {
  const styles = useMyTripsStyles();
  return <span className={mergeClasses(styles.chip, styles.status, trip.status === "ballot-pending" ? styles.pending : styles.planning)}>
    {trip.status === "ballot-pending" ? "Ballot pending" : "Planning"}
  </span>;
}

function TrackerCard({ entries }: { entries: TrackerEntry[] }) {
  const styles = useDashboardStyles();
  const next = nextTrackerEvent(entries);
  const first = orderTrackerEntries(entries)[0];
  return <section className={styles.section}><h2>Race Tracker</h2>
    <Link className={styles.tracker} to="/tracker">
      <strong>Tracking {entries.length} {entries.length === 1 ? "race" : "races"}</strong>
      <span>Next: {next ? `${next.label} ${formatResultsDate(next.date)} — ${next.entry.raceName}`
        : `${first.raceName} — ${TRACKER_STATUS_LABELS[first.status]}`}</span>
      <ArrowRight size={16} aria-hidden="true" />
    </Link>
  </section>;
}
