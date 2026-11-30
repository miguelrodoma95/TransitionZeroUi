import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { ArrowLeft, Briefcase, CalendarDays, ListChecks } from "lucide-react";
import { Brand } from "../Brand/Brand";
import { getRace } from "../../services/raceCatalog";
import type { RaceEvent } from "../../services/raceCatalog";
import { formatRaceDate, raceMonths, shiftDate } from "../../services/raceDates";
import { createTrip } from "../../services/tripsService";
import { getAuthErrorMessage } from "../../services/authService";
import { useTripStyles } from "./Trip.styles";

export function CreateTrip() {
  const styles = useTripStyles();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const raceId = params.get("raceId");
  const [manual, setManual] = useState(!raceId);
  const [race, setRace] = useState<RaceEvent | null>(null);
  const [loading, setLoading] = useState(Boolean(raceId));
  const [loadError, setLoadError] = useState("");
  const [retry, setRetry] = useState(0);
  const [name, setName] = useState("");
  const [raceName, setRaceName] = useState("");
  const [city, setCity] = useState("");
  const [raceDate, setRaceDate] = useState("");
  const [arrive, setArrive] = useState("");
  const [depart, setDepart] = useState("");
  const [nameEdited, setNameEdited] = useState(false);
  const [arriveEdited, setArriveEdited] = useState(false);
  const [departEdited, setDepartEdited] = useState(false);
  const [error, setError] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const busy = useRef(false);

  useEffect(() => {
    setManual(!raceId);
    setRace(null);
    setLoadError("");
    if (!raceId) { setLoading(false); return; }
    const controller = new AbortController();
    setLoading(true);
    getRace(raceId, controller.signal).then((value) => {
      if (controller.signal.aborted) return;
      setRace(value);
      setName(`${value.name} — ${value.city}`);
      setArrive(value.nextDate ? (value.nextEndDate ? value.nextDate : shiftDate(value.nextDate, -1)) : "");
      setDepart(value.nextDate ? (value.nextEndDate ?? shiftDate(value.nextDate, 2)) : "");
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setLoadError(getAuthErrorMessage(failure));
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [raceId, retry]);

  const enterManual = () => {
    setManual(true);
    setName(""); setRaceName(""); setCity(""); setRaceDate(""); setArrive(""); setDepart("");
    setNameEdited(false); setArriveEdited(false); setDepartEdited(false); setError("");
  };
  const updateManualName = (nextRace: string, nextCity: string) => {
    if (!nameEdited) setName(nextRace && nextCity ? `${nextRace} — ${nextCity}` : "");
  };
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy.current) return;
    if (!name.trim()) { setError("Enter a trip name."); return; }
    if (manual && (!raceName.trim() || !city.trim() || !raceDate)) { setError("Enter the race name, race date and city."); return; }
    if (depart < arrive) { setError("Depart date must be on or after the arrive date."); return; }
    if (!manual && (!race || race.entryType !== "open" || race.id !== raceId)) return;
    busy.current = true;
    setSubmitting(true); setError("");
    try {
      const source = manual
        ? { manualRace: { name: raceName.trim(), city: city.trim(), raceDate } }
        : { raceId: race!.id };
      const trip = await createTrip({ ...source, name: name.trim(), arriveDate: arrive, departDate: depart });
      navigate(`/trips/${encodeURIComponent(trip.id)}`);
    } catch (failure: unknown) {
      setError(getAuthErrorMessage(failure));
    } finally { busy.current = false; setSubmitting(false); }
  };

  return <div className={styles.page}>
    <header className={styles.top}><Brand slate /></header>
    <main className={styles.content}>
      <Link to="/races" className={styles.back}><ArrowLeft size={15} /> Back to races</Link>
      <p className={styles.eyebrow}>YOUR NEXT START LINE</p>
      <h1 className={styles.title}>Create your <em>trip.</em></h1>
      <p className={styles.subtitle}>Start with the essentials. The rest can come later.</p>
      <div className={styles.layout}>
        <section className={styles.panel} aria-label="Create trip">
          {!manual && loading ? <p role="status">Loading race...</p>
            : !manual && loadError ? <div role="alert"><p>{loadError}</p><button className={styles.link} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button> <Link className={styles.link} to="/races">Back to races</Link></div>
            : !manual && race && race.entryType !== "open" ? <div><h2>This race is tracked, not planned.</h2><p className={styles.note}>Choose “Track it” in the race picker to follow this race.</p><p><Link className={styles.link} to="/races">Back to races</Link></p></div>
            : <form onSubmit={(event) => { void submit(event); }}>
              <div className={styles.sectionHeader}><h2>{manual ? "Your race" : "Selected race"}</h2><Link to="/races" className={styles.link}>Change race</Link></div>
              {manual ? <div className={styles.fields}>
                <div className={styles.field}><label htmlFor="manual-race">Race name</label><input id="manual-race" required value={raceName} onChange={(event) => { setRaceName(event.target.value); updateManualName(event.target.value, city); }} /></div>
                <div className={styles.field}><label htmlFor="race-date">Race date</label><input id="race-date" type="date" required value={raceDate} onChange={(event) => { const date = event.target.value; setRaceDate(date); if (!arriveEdited) setArrive(shiftDate(date, -1)); if (!departEdited) setDepart(shiftDate(date, 2)); }} /></div>
                <div className={styles.field}><label htmlFor="race-city">City</label><input id="race-city" required value={city} onChange={(event) => { setCity(event.target.value); updateManualName(raceName, event.target.value); }} /></div>
              </div> : race && <>
                <div className={styles.race}>
                  {race.series !== null && <span className={styles.eyebrow}>{race.series}</span>}
                  <h3 className={styles.raceName}>{race.name}</h3>
                  <p className={styles.meta}>{race.city}, {race.country} · {race.distanceLabel}</p>
                  <div className={styles.dateLine}>{race.nextDate ? <span className={styles.exact}>{formatRaceDate(race.nextDate, race.nextEndDate)}</span> : <span className={styles.usual}>Usually in {raceMonths[race.typicalMonth - 1]}</span>}<span className={styles.pill}>Entries open</span></div>
                </div>
                <button type="button" className={`${styles.link} ${styles.manualLink}`} onClick={enterManual}>Race not in the catalog? Enter it manually instead</button>
              </>}
              <div className={styles.divider} />
              <div className={styles.sectionHeader}><h2>Trip details</h2></div>
              <div className={styles.fields}>
                <div className={styles.field}><label htmlFor="trip-name">Trip name</label><input id="trip-name" required value={name} onChange={(event) => { setName(event.target.value); setNameEdited(true); }} /></div>
                <div className={styles.dateFields}>
                  <div className={styles.field}><label htmlFor="arrive">Arrive</label><input id="arrive" type="date" required value={arrive} aria-describedby={!manual && race && !race.nextDate ? "date-note" : undefined} onChange={(event) => { setArrive(event.target.value); setArriveEdited(true); }} /></div>
                  <div className={styles.field}><label htmlFor="depart">Depart</label><input id="depart" type="date" required value={depart} min={arrive || undefined} aria-describedby={!manual && race && !race.nextDate ? "date-note" : undefined} onChange={(event) => { setDepart(event.target.value); setDepartEdited(true); }} /></div>
                </div>
                {!manual && race && !race.nextDate && <p id="date-note" className={styles.note}>Usually in {raceMonths[race.typicalMonth - 1]} — pick your dates</p>}
                {error && <p className={styles.error} role="alert">{error}</p>}
                <div><button className={styles.button} type="submit" disabled={submitting}>{submitting ? "Creating trip..." : "Create trip"}</button></div>
              </div>
            </form>}
        </section>
        <aside className={styles.panel} aria-labelledby="next-title">
          <h2 className={styles.railTitle} id="next-title">What happens next</h2>
          <p className={styles.note}>You can add the details inside your trip.</p>
          <div className={styles.railItem}><Briefcase size={19} className={styles.railIcon} aria-hidden="true" /><div><strong>Travel &amp; lodging</strong><p>Keep your travel details together.</p></div></div>
          <div className={styles.railItem}><CalendarDays size={19} className={styles.railIcon} aria-hidden="true" /><div><strong>Itinerary</strong><p>Build your race weekend plan.</p></div></div>
          <div className={styles.railItem}><ListChecks size={19} className={styles.railIcon} aria-hidden="true" /><div><strong>Gear checklist</strong><p>Make sure nothing gets left behind.</p></div></div>
        </aside>
      </div>
    </main>
  </div>;
}
