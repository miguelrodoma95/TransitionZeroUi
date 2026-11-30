import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { ArrowLeft, ArrowRight } from "lucide-react";
import { Brand } from "../Brand/Brand";
import { getAuthErrorMessage } from "../../services/authService";
import { formatRaceDate } from "../../services/raceDates";
import { getTrips, recordResult } from "../../services/tripsService";
import type { Trip, TripResult } from "../../services/tripsService";
import { daysUntil, localToday } from "./tripDates";
import { useMyTripsStyles } from "./MyTrips.styles";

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
  const upcoming = trips.filter((trip) => (trip.raceStartDate ?? trip.arriveDate) >= today);
  const history = trips.filter((trip) => (trip.raceStartDate ?? trip.arriveDate) < today)
    .sort((a, b) => (b.raceStartDate ?? b.arriveDate).localeCompare(a.raceStartDate ?? a.arriveDate));
  const selectTab = (nextPast: boolean) => setParams(nextPast ? { tab: "past" } : {});

  return <div className={styles.page}>
    <header className={styles.top}><Brand slate /></header>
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
        {loading ? <p role="status">Loading your trips...</p>
          : error ? <div role="alert"><p>{error}</p><button className={styles.retry} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
          : past ? history.length === 0 ? <div className={styles.empty}><p>No past races yet.</p></div>
            : <div className={styles.list}>{history.map((trip) => <PastTrip key={trip.id} trip={trip} onSaved={(updated) => setTrips((current) => current.map((item) => item.id === updated.id ? updated : item))} />)}</div>
          : upcoming.length === 0 ? <div className={styles.empty}><p>No trips yet.</p><Link className={styles.primary} to="/races">Plan a race</Link></div>
            : <div className={styles.list}>{upcoming.map((trip) => {
              const days = trip.raceStartDate ? daysUntil(trip.raceStartDate, today) : null;
              return <Link key={trip.id} to={`/trips/${encodeURIComponent(trip.id)}`} className={mergeClasses(styles.row, styles.rowLink)}>
                <div><h2>{trip.name}</h2><p>{trip.raceName} · {trip.city}</p><p>{trip.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : "Date to be confirmed"}</p><span className={mergeClasses(styles.chip, styles.status, trip.status === "ballot-pending" ? styles.pending : styles.planning)}>{trip.status === "ballot-pending" ? "Ballot pending" : "Planning"}</span></div>
                <div className={styles.rowActions}>
                  {days !== null && <span className={mergeClasses(styles.chip, styles.countdown)}>{days === 0 ? "Today" : days === 1 ? "Tomorrow" : `in ${days} days`}</span>}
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
  const [finished, setFinished] = useState(false);
  const [time, setTime] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const save = async (result: TripResult, finishTime: string | null) => {
    if (saving) return;
    setSaving(true); setError("");
    try { onSaved(await recordResult(trip.id, result, finishTime)); }
    catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setSaving(false); }
  };
  const label = trip.result === "finished" ? `Finished${trip.finishTime ? ` · ${trip.finishTime}` : ""}` : trip.result?.toUpperCase();
  return <article className={styles.row}>
    <div><h2><Link className={styles.tripLink} to={`/trips/${encodeURIComponent(trip.id)}`}>{trip.name}</Link></h2><p>{trip.city}</p><p>{trip.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : "Date to be confirmed"}</p></div>
    <div className={styles.resultArea}>
      {trip.result ? <span className={mergeClasses(styles.chip, styles.result)}>{label}</span> : <>
        <span className={styles.prompt}>How did it go?</span>
        <div className={styles.resultButtons}>
          <button type="button" disabled={saving} onClick={() => { setFinished(true); setError(""); }}>Finished</button>
          <button type="button" disabled={saving} onClick={() => { void save("dnf", null); }}>DNF</button>
          <button type="button" disabled={saving} onClick={() => { void save("dns", null); }}>DNS</button>
        </div>
        {finished && <form className={styles.timeForm} onSubmit={(event) => { event.preventDefault(); void save("finished", time.trim() || null); }}>
          <label htmlFor={`time-${trip.id}`}>Finish time (optional)</label>
          <div><input id={`time-${trip.id}`} placeholder="H:MM:SS" value={time} onChange={(event) => setTime(event.target.value)} /><button type="submit" disabled={saving}>Save</button></div>
        </form>}
      </>}
      {error && <p className={styles.error} role="alert">{error}</p>}
    </div>
  </article>;
}
