import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { ArrowLeft } from "lucide-react";
import { getRace } from "../../services/raceCatalog";
import type { RaceEvent } from "../../services/raceCatalog";
import { formatRaceDate, formatTripWindow, raceMonths, shiftDate } from "../../services/raceDates";
import { createTrip, recordResult } from "../../services/tripsService";
import type { TripResult } from "../../services/tripsService";
import { AuthApiError, getAuthErrorMessage } from "../../services/authService";
import { useTripStyles } from "./Trip.styles";
import { localToday } from "./tripDates";
import { TravelModeControl } from "./TravelModeControl";
import { OfficialSiteLink } from "../RacePicker/OfficialSiteLink";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";
import { DateInput } from "../DateInput/DateInput";
import { dateAnchor, validDate } from "../DateInput/dateAnchor";

export function CreateTrip() {
  const styles = useTripStyles();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const raceId = params.get("raceId");
  const pastRace = params.get("past") === "1";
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
  const [isLocal, setIsLocal] = useState(false);
  const [result, setResult] = useState<TripResult | "">("");
  const [finishTime, setFinishTime] = useState("");
  const [createdTripId, setCreatedTripId] = useState<string | null>(null);
  const [nameEdited, setNameEdited] = useState(false);
  const [arriveEdited, setArriveEdited] = useState(false);
  const [departEdited, setDepartEdited] = useState(false);
  const [error, setError] = useState("");
  const [existingTripId, setExistingTripId] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const busy = useRef(false);
  const monthOnly = !manual && race !== null && !race.nextDate;
  const showTravelDates = !isLocal;
  const localStart = manual ? (validDate(raceDate) ? raceDate : "") : race?.nextDate;
  const localEnd = manual ? raceDate : race?.nextEndDate ?? localStart;
  const anchor = dateAnchor(null, arrive, manual ? raceDate : race?.nextDate, manual ? null : race?.typicalMonth, pastRace);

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
      setArrive(value.nextDate ? shiftDate(value.nextDate, -1) : "");
      setDepart(value.nextDate ? shiftDate(value.nextEndDate ?? value.nextDate, 2) : "");
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setLoadError(getAuthErrorMessage(failure));
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [raceId, retry]);

  const enterManual = () => {
    setManual(true);
    setName(""); setRaceName(""); setCity(""); setRaceDate("");
    setNameEdited(false); setError("");
  };
  const updateManualName = (nextRace: string, nextCity: string) => {
    if (!nameEdited) setName(nextRace && nextCity ? `${nextRace} — ${nextCity}` : "");
  };
  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (busy.current) return;
    if (!name.trim()) { setError("Enter a trip name."); return; }
    if (manual && (!raceName.trim() || !city.trim() || !raceDate)) { setError("Enter the race name, race date and city."); return; }
    if (pastRace && raceDate >= localToday()) { setError("Enter a race date before today."); return; }
    if (showTravelDates && depart < arrive) { setError("Depart date must be on or after the arrive date."); return; }
    if (!manual && (!race || race.entryType !== "open" || race.id !== raceId)) return;
    if (pastRace && !result) { setError("Select a result."); return; }
    const time = result === "finished" ? finishTime.trim() || null : null;
    if (pastRace && time && !/^(?:[0-9]+:[0-5][0-9]:[0-5][0-9]|[0-5][0-9]:[0-5][0-9])$/.test(time)) {
      setError("Enter a finish time in H:MM:SS or MM:SS format."); return;
    }
    busy.current = true;
    setSubmitting(true); setError(""); setExistingTripId(null);
    let tripId = createdTripId;
    try {
      if (!tripId) {
        const source = manual
          ? { manualRace: { name: raceName.trim(), city: city.trim(), raceDate } }
          : { raceId: race!.id };
        const trip = await createTrip({ ...source, name: name.trim(), ...(isLocal ? { isLocal: true } : {}), ...(showTravelDates ? { arriveDate: arrive, departDate: depart } : {}) });
        tripId = trip.id;
        if (pastRace) setCreatedTripId(trip.id);
      }
      if (pastRace && result) await recordResult(tripId, result, time);
      navigate(pastRace ? "/trips?tab=past" : `/trips/${encodeURIComponent(tripId)}`);
    } catch (failure: unknown) {
      if (failure instanceof AuthApiError && failure.status === 409 && failure.existingTripId) {
        setExistingTripId(failure.existingTripId);
        setError("You already have a trip for this race");
      } else setError(`${tripId && pastRace ? "Trip created, but the result was not saved. Try again. " : ""}${getAuthErrorMessage(failure)}`);
    } finally { busy.current = false; setSubmitting(false); }
  };

  return <div className={styles.page}>
    <main className={styles.content}>
      <Link to={pastRace ? "/trips?tab=past" : "/races"} className={styles.back}><ArrowLeft size={15} /> {pastRace ? "Back to race history" : "Back to races"}</Link>
      <p className={styles.createEyebrow}>CREATE TRIP</p>
      <h1 className={styles.createTitle}>{pastRace ? "Record a past race." : <>Build the weekend around <em>it.</em></>}</h1>
      <div className={styles.layout}>
        <section aria-label="Create trip">
          {!manual && loading ? <p role="status">Loading race...</p>
            : !manual && loadError ? <div role="alert"><p>{loadError}</p><button className={styles.link} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button> <Link className={styles.link} to="/races">Back to races</Link></div>
            : !manual && race && race.entryType !== "open" ? <div className={styles.panel}><h2>This race is tracked, not planned.</h2><p className={styles.note}>Choose “Track it” in the race picker to follow this race.</p><p><Link className={styles.link} to="/races">Back to races</Link></p></div>
            : <form onSubmit={(event) => { void submit(event); }}>
              {manual ? <div className={styles.manualFields}>
                <div className={styles.sectionHeader}><h2>Your race</h2>{!pastRace && <Link to="/races" className={styles.link}>Change race</Link>}</div>
                <div className={styles.fields}>
                  <div className={styles.field}><label htmlFor="manual-race">Race name</label><input id="manual-race" required disabled={Boolean(createdTripId)} value={raceName} onChange={(event) => { setRaceName(event.target.value); updateManualName(event.target.value, city); }} /></div>
                  <div className={styles.field}><label htmlFor="race-date">Race date</label><DateInput id="race-date" required disabled={Boolean(createdTripId)} max={pastRace ? shiftDate(localToday(), -1) : undefined} anchor={anchor} value={raceDate} onChange={(date) => { setRaceDate(date); if (!arriveEdited) setArrive(validDate(date) ? shiftDate(date, -1) : ""); if (!departEdited) setDepart(validDate(date) ? shiftDate(date, 2) : ""); }} /></div>
                  <div className={styles.field}><label htmlFor="race-city">City</label><input id="race-city" required disabled={Boolean(createdTripId)} value={city} onChange={(event) => { setCity(event.target.value); updateManualName(raceName, event.target.value); }} /></div>
                </div>
              </div> : race && <>
                <div className={styles.race}>
                  {race.series !== null && <span className={styles.raceEyebrow}>{race.series}</span>}
                  <h2 className={styles.raceName}>{race.name}</h2>
                  <p className={styles.meta}>{race.city}, {race.country} · {race.distanceLabel}</p>
                  <div className={styles.dateLine}>{race.nextDate ? <span className={styles.exact}>{formatRaceDate(race.nextDate, race.nextEndDate)}</span> : <span className={styles.usual}>Usually in {raceMonths[race.typicalMonth - 1]}</span>}<OfficialSiteLink url={race.officialUrl} className={styles.officialSiteOnDark} /></div>
                  <div className={styles.raceFooter}>
                    <span>Wrong race?</span>
                    <Link to="/races" className={styles.changeRace}>Change race</Link>
                    <button type="button" className={styles.changeRace} onClick={enterManual}>or enter details manually</button>
                  </div>
                </div>
              </>}
              <div className={styles.fields}>
                <div className={styles.field}><label htmlFor="trip-name">Trip name</label><input id="trip-name" required disabled={Boolean(createdTripId)} value={name} onChange={(event) => { setName(event.target.value); setNameEdited(true); }} /></div>
                <TravelModeControl isLocal={isLocal} onChange={setIsLocal} disabled={Boolean(createdTripId)} />
                {isLocal && localStart && localEnd && <div className={styles.localWindow}>
                  <strong>Trip window — {formatTripWindow(shiftDate(localStart, -1), localEnd)}</strong>
                  <p className={styles.note}>Set from the race dates: the day before (packet pickup) through race day.</p>
                  <p className={styles.note}>Nothing to answer here — the dates exist, they just aren't asked.</p>
                </div>}
                {showTravelDates && <><div className={styles.dateFields}>
                  <div className={styles.field}><label htmlFor="arrive">Arrive</label><DateInput id="arrive" required disabled={Boolean(createdTripId)} value={arrive} anchor={anchor} describedBy={monthOnly ? "date-note" : undefined} onChange={(date) => { setArrive(date); setArriveEdited(true); }} /></div>
                  <div className={styles.field}><label htmlFor="depart">Depart</label><DateInput id="depart" required disabled={Boolean(createdTripId)} value={depart} min={arrive || undefined} anchor={anchor} describedBy={monthOnly ? "date-note" : undefined} onChange={(date) => { setDepart(date); setDepartEdited(true); }} /></div>
                </div>
                {monthOnly && race
                  ? <p id="date-note" className={styles.note}>Usually in {raceMonths[race.typicalMonth - 1]} — pick your dates</p>
                  : (!manual || raceDate) && <p className={styles.note}>Prefilled from the race dates. Adjust them for travel days.</p>}</>}
                {pastRace && <>
                  <div className={styles.field}><label htmlFor="race-result">Result</label><SharedDropdown id="race-result" required value={result} onChange={setResult} options={[{ value: "", label: "Select a result" }, { value: "finished", label: "Finished" }, { value: "dnf", label: "DNF" }, { value: "dns", label: "DNS" }]} /></div>
                  {result === "finished" && <div className={styles.field}><label htmlFor="finish-time">Finish time (optional)</label><input id="finish-time" placeholder="H:MM:SS" value={finishTime} onChange={(event) => setFinishTime(event.target.value)} /></div>}
                </>}
                {error && <p className={styles.error} role="alert">{error} {existingTripId && <Link to={`/trips/${encodeURIComponent(existingTripId)}`}>Open trip</Link>}</p>}
                <div className={styles.actions}>
                  <button className={styles.button} type="submit" disabled={submitting}>{submitting ? "Creating trip..." : "Create trip"}</button>
                </div>
              </div>
            </form>}
        </section>
        <aside className={styles.panel} aria-labelledby="next-title">
          <h2 className={styles.railTitle} id="next-title">What happens next</h2>
          <ol className={styles.railList}>
            <li className={styles.railItem}><span className={styles.railNumber} aria-hidden="true">1</span><div><strong>Trip home is created</strong><p>Race details, dates, and status in one place.</p></div></li>
            <li className={styles.railItem}><span className={styles.railNumber} aria-hidden="true">2</span><div><strong>{isLocal ? "Travel stays quiet" : "Add travel & lodging"}</strong><p>{isLocal ? "One quiet line, until you add travel." : "Flights, hotel, and confirmation codes."}</p></div></li>
            <li className={styles.railItem}><span className={styles.railNumber} aria-hidden="true">3</span><div><strong>Plan the days</strong><p>Itinerary and map, day by day.</p></div></li>
            <li className={styles.railItem}><span className={styles.railNumber} aria-hidden="true">4</span><div><strong>Pack with the checklist</strong><p>Gear essentials, ready to tick off.</p></div></li>
          </ol>
          <p className={styles.railFootnote}>Nothing is booked or shared by creating a trip.</p>
        </aside>
      </div>
    </main>
  </div>;
}
