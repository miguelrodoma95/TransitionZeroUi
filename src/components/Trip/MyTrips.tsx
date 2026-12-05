import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { ArrowLeft, ArrowRight } from "lucide-react";
import { getAuthErrorMessage } from "../../services/authService";
import { formatRaceDate } from "../../services/raceDates";
import { getTrips } from "../../services/tripsService";
import type { Trip } from "../../services/tripsService";
import { TripListSkeleton } from "../Skeleton/PageSkeletons";
import { daysUntil, formatCountdown, localToday, unannouncedTripDate } from "./tripDates";
import { useMyTripsStyles } from "./MyTrips.styles";
import { TripResultPrompt } from "./TripResultPrompt";

export function MyTrips() {
  const styles = useMyTripsStyles();
  const [params, setParams] = useSearchParams();
  const past = params.get("tab") === "past";
  const [trips, setTrips] = useState<Trip[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true); setError("");
    getTrips(controller.signal).then((value) => {
      if (!controller.signal.aborted) setTrips(value);
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setError(getAuthErrorMessage(failure));
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [retry]);

  const today = localToday();
  const upcoming = trips.filter((trip) => { const date = trip.raceStartDate ?? trip.arriveDate; return date === null || date >= today; });
  const history = trips.filter((trip) => { const date = trip.raceStartDate ?? trip.arriveDate; return date !== null && date < today; })
    .sort((a, b) => (b.raceStartDate ?? b.arriveDate ?? "").localeCompare(a.raceStartDate ?? a.arriveDate ?? ""));
  const selectTab = (nextPast: boolean) => setParams(nextPast ? { tab: "past" } : {});

  return <div className={styles.page}>
    <main className={styles.content}>
      <Link to="/dashboard" className={styles.back}><ArrowLeft size={15} /> Back to overview</Link>
      <p className={styles.eyebrow}>YOUR RACE TRAVEL</p>
      <h1 className={styles.title}>My <em>trips.</em></h1>
      <p className={styles.subtitle}>Every start line, all in one place.</p>
      <div className={styles.tabRow}>
        <div className={styles.tabs} role="tablist" aria-label="Trips">
          <button type="button" role="tab" id="upcoming-tab" aria-controls="trips-panel" aria-selected={!past} tabIndex={past ? -1 : 0} className={mergeClasses(styles.tab, !past && styles.activeTab)} onClick={() => selectTab(false)} onKeyDown={(event) => { if (event.key === "ArrowRight" || event.key === "ArrowLeft") { event.preventDefault(); selectTab(true); document.getElementById("past-tab")?.focus(); } }}>Upcoming</button>
          <button type="button" role="tab" id="past-tab" aria-controls="trips-panel" aria-selected={past} tabIndex={past ? 0 : -1} className={mergeClasses(styles.tab, past && styles.activeTab)} onClick={() => selectTab(true)} onKeyDown={(event) => { if (event.key === "ArrowRight" || event.key === "ArrowLeft") { event.preventDefault(); selectTab(false); document.getElementById("upcoming-tab")?.focus(); } }}>Past</button>
        </div>
        {past && <Link to="/trips/new?past=1" className={styles.add}>+ Add a past race</Link>}
      </div>
      <section id="trips-panel" role="tabpanel" aria-labelledby={past ? "past-tab" : "upcoming-tab"}>
        {loading ? <TripListSkeleton />
          : error ? <div role="alert"><p>{error}</p><button className={styles.retry} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
          : past ? history.length === 0 ? <div className={styles.empty}><p>No past races yet.</p></div>
            : <div className={styles.list}>{history.map((trip) => <PastTrip key={trip.id} trip={trip} onSaved={(updated) => setTrips((current) => current.map((item) => item.id === updated.id ? updated : item))} />)}</div>
          : upcoming.length === 0 ? <div className={styles.empty}><p>No trips yet.</p><Link className={styles.primary} to="/races">Plan a race</Link></div>
            : <div className={styles.list}>{upcoming.map((trip) => {
              const days = trip.raceStartDate ? daysUntil(trip.raceStartDate, today) : null;
              return <Link key={trip.id} to={`/trips/${encodeURIComponent(trip.id)}`} className={mergeClasses(styles.row, styles.rowLink)}>
                <div><h2>{trip.name}</h2><p>{trip.raceName} · {trip.city}</p><p>{trip.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : unannouncedTripDate(trip)}</p><span className={mergeClasses(styles.chip, styles.status, trip.status === "ballot-pending" ? styles.pending : styles.planning)}>{trip.status === "ballot-pending" ? "Ballot pending" : "Planning"}</span></div>
                <div className={styles.rowActions}>
                  {days !== null && <span className={mergeClasses(styles.chip, styles.countdown)}>{formatCountdown(days)}</span>}
                  <ArrowRight size={17} aria-hidden="true" />
                </div>
              </Link>;
            })}</div>}
      </section>
    </main>
  </div>;
}

function PastTrip({ trip, onSaved }: { trip: Trip; onSaved: (trip: Trip) => void }) {
  const styles = useMyTripsStyles();
  return <article className={styles.row}>
    <div><h2><Link className={styles.tripLink} to={`/trips/${encodeURIComponent(trip.id)}`}>{trip.name}</Link></h2><p>{trip.city}</p><p>{trip.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : "Date to be confirmed"}</p></div>
    <TripResultPrompt trip={trip} onSaved={onSaved} />
  </article>;
}
