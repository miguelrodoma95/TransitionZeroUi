import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { ArrowLeft } from "lucide-react";
import { Brand } from "../Brand/Brand";
import { getTrip } from "../../services/tripsService";
import type { Trip } from "../../services/tripsService";
import { formatRaceDate } from "../../services/raceDates";
import { getAuthErrorMessage } from "../../services/authService";
import { useTripStyles } from "./Trip.styles";

export function TripLanding() {
  const styles = useTripStyles();
  const { id = "" } = useParams();
  const [trip, setTrip] = useState<Trip | null>(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setTrip(null); setError(""); setLoading(true);
    getTrip(id, controller.signal).then((value) => {
      if (!controller.signal.aborted) setTrip(value);
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setError(getAuthErrorMessage(failure));
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [id, retry]);

  const raceDate = trip?.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : "Date to be confirmed";
  return <div className={styles.page}>
    <header className={styles.top}><Brand slate /></header>
    <main className={styles.content}>
      <Link to="/dashboard" className={styles.back}><ArrowLeft size={15} /> Back to overview</Link>
      {loading ? <p role="status">Loading your trip...</p> : error ? <div role="alert"><p>{error}</p><button className={styles.link} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
        : trip && <>
          <p className={styles.eyebrow}>YOUR TRIP</p>
          <h1 className={styles.title}>{trip.name}</h1>
          <p className={styles.subtitle}>{trip.raceName} · {trip.city} · {raceDate}</p>
          <span className={mergeClasses(styles.pill, trip.status === "ballot-pending" ? styles.pending : styles.planning)}>{trip.status === "ballot-pending" ? "Ballot pending" : "Planning"}</span>
          <section className={mergeClasses(styles.panel, styles.keyDates)} aria-labelledby="key-dates-title">
            <div className={styles.sectionHeader}><h2 id="key-dates-title">Key Dates</h2></div>
            <div className={styles.strip}>
              <div><span className={styles.stripLabel}>Arrive</span><strong>{formatRaceDate(trip.arriveDate, null)}</strong></div>
              <div><span className={styles.stripLabel}>Race day</span><strong>{raceDate}</strong></div>
              <div><span className={styles.stripLabel}>Depart</span><strong>{formatRaceDate(trip.departDate, null)}</strong></div>
            </div>
          </section>
        </>}
    </main>
  </div>;
}
