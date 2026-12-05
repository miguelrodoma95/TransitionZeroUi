import { useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { ArrowLeft } from "lucide-react";
import { deleteTrip, getTrip, updateTrip } from "../../services/tripsService";
import type { Trip } from "../../services/tripsService";
import { formatRaceDate } from "../../services/raceDates";
import { getAuthErrorMessage } from "../../services/authService";
import { useTripStyles } from "./Trip.styles";
import { TripDetailSkeleton } from "../Skeleton/PageSkeletons";
import { localToday } from "./tripDates";
import { TripResultPrompt } from "./TripResultPrompt";
import { TravelDetails } from "./TravelDetails";
import { Itinerary } from "./Itinerary";
import { Gear } from "./Gear";
import type { AthleteProfile } from "../../types";
import { OfficialSiteLink } from "../RacePicker/OfficialSiteLink";
import { DateInput } from "../DateInput/DateInput";
import { dateAnchor } from "../DateInput/dateAnchor";

export function TripLanding({ profile, onProfileChange, travelTab = false, itineraryTab = false, gearTab = false }: {
  profile: AthleteProfile; onProfileChange: (profile: AthleteProfile) => void; travelTab?: boolean; itineraryTab?: boolean; gearTab?: boolean;
}) {
  const styles = useTripStyles();
  const navigate = useNavigate();
  const { id = "" } = useParams();
  const [trip, setTrip] = useState<Trip | null>(null);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(true);
  const [retry, setRetry] = useState(0);
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState("");
  const [arrive, setArrive] = useState("");
  const [depart, setDepart] = useState("");
  const [editError, setEditError] = useState("");
  const [saving, setSaving] = useState(false);
  const [addingTravel, setAddingTravel] = useState(false);
  const [travelError, setTravelError] = useState("");
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const [deleteError, setDeleteError] = useState("");
  const [deleting, setDeleting] = useState(false);
  const busy = useRef(false);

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

  const startEditing = () => {
    if (!trip) return;
    setName(trip.name); setArrive(trip.arriveDate ?? ""); setDepart(trip.departDate ?? "");
    setEditError(""); setEditing(true);
  };
  const save = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!trip || busy.current) return;
    busy.current = true; setSaving(true); setEditError("");
    try {
      const updated = await updateTrip(trip.id, { name, ...(arrive && depart ? { arriveDate: arrive, departDate: depart } : {}) });
      setTrip((current) => current && current.id === updated.id
        ? { ...current, name: updated.name, arriveDate: updated.arriveDate, departDate: updated.departDate } : current);
      setEditing(false);
    } catch (failure: unknown) {
      setEditError(getAuthErrorMessage(failure));
    } finally { busy.current = false; setSaving(false); }
  };
  const remove = async () => {
    if (!trip || busy.current) return;
    busy.current = true; setDeleting(true); setDeleteError("");
    try {
      await deleteTrip(trip.id);
      navigate("/trips");
    } catch (failure: unknown) {
      setDeleteError(getAuthErrorMessage(failure));
    } finally { busy.current = false; setDeleting(false); }
  };
  const addTravel = async () => {
    if (!trip || busy.current) return;
    busy.current = true; setAddingTravel(true); setTravelError("");
    try {
      const updated = await updateTrip(trip.id, { isLocal: false });
      setTrip((current) => current && current.id === updated.id ? { ...current, isLocal: updated.isLocal } : current);
    } catch (failure: unknown) { setTravelError(getAuthErrorMessage(failure)); }
    finally { busy.current = false; setAddingTravel(false); }
  };

  const raceDate = trip?.raceStartDate ? formatRaceDate(trip.raceStartDate, trip.raceEndDate) : "Date to be confirmed";
  const tripDate = trip?.raceStartDate ?? trip?.arriveDate;
  return <div className={styles.page}>
    <main className={styles.content}>
      <Link to="/dashboard" className={styles.back}><ArrowLeft size={15} /> Back to overview</Link>
      {loading ? <TripDetailSkeleton /> : error ? <div role="alert"><p>{error}</p><button className={styles.link} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
        : trip && <>
          <p className={styles.eyebrow}>YOUR TRIP</p>
          <div className={styles.detailHeading}>
            <h1 className={styles.title}>{trip.name}</h1>
            {!editing && <button className={styles.link} type="button" onClick={startEditing}>Edit</button>}
          </div>
          <p className={styles.subtitle}>{trip.raceName} · {trip.city} · {raceDate}{trip.officialUrl !== null && <> · <OfficialSiteLink url={trip.officialUrl} className={styles.officialSite} /></>}</p>
          <div className={styles.detailStatus}>
            <span className={mergeClasses(styles.pill, trip.status === "ballot-pending" ? styles.pending : styles.planning)}>{trip.status === "ballot-pending" ? "Ballot pending" : "Planning"}</span>
            {tripDate && tripDate < localToday() && <TripResultPrompt trip={trip} onSaved={(updated) => setTrip((current) => current && current.id === updated.id ? { ...current, result: updated.result, finishTime: updated.finishTime, resultPromptDismissedAt: updated.resultPromptDismissedAt } : current)} />}
          </div>
          {trip.status === "ballot-pending" && <p className={styles.banner}>Entry pending — you're in the {trip.raceName} ballot. Entry status lives in the Tracker.</p>}
          {editing && <form className={mergeClasses(styles.panel, styles.editForm)} onSubmit={(event) => { void save(event); }}>
            <div className={styles.fields}>
              <div className={styles.field}><label htmlFor="edit-trip-name">Trip name</label><input id="edit-trip-name" required value={name} onChange={(event) => setName(event.target.value)} /></div>
              {(trip.arriveDate !== null || trip.departDate !== null) && <div className={styles.dateFields}>
                <div className={styles.field}><label htmlFor="edit-arrive">Arrive{!trip.arriveDate && !arrive && !depart && " (optional)"}</label><DateInput id="edit-arrive" required={Boolean(trip.arriveDate || arrive || depart)} value={arrive} anchor={dateAnchor(null, trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} onChange={setArrive} /></div>
                <div className={styles.field}><label htmlFor="edit-depart">Depart{!trip.departDate && !arrive && !depart && " (optional)"}</label><DateInput id="edit-depart" required={Boolean(trip.departDate || arrive || depart)} value={depart} anchor={dateAnchor(null, trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} onChange={setDepart} /></div>
              </div>}
              {editError && <p className={styles.error} role="alert">{editError}</p>}
              <div className={styles.actions}>
                <button className={styles.button} type="submit" disabled={saving}>{saving ? "Saving..." : "Save"}</button>
                <button className={styles.link} type="button" disabled={saving} onClick={() => setEditing(false)}>Cancel</button>
              </div>
            </div>
          </form>}
          <nav className={styles.tabs} aria-label="Trip sections">
            <Link to={`/trips/${trip.id}`} aria-current={!travelTab && !itineraryTab && !gearTab ? "page" : undefined}>Overview</Link>
            <Link to={`/trips/${trip.id}/travel`} aria-current={travelTab ? "page" : undefined}>Travel &amp; Lodging</Link>
            <Link to={`/trips/${trip.id}/itinerary`} aria-current={itineraryTab ? "page" : undefined}>Itinerary</Link>
            <Link to={`/trips/${trip.id}/gear`} aria-current={gearTab ? "page" : undefined}>Gear</Link>
          </nav>
          {!itineraryTab && !gearTab && <TravelDetails tripId={trip.id} dateAnchor={dateAnchor(null, trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} overview={!travelTab} profile={profile} onProfileChange={onProfileChange} isLocal={trip.isLocal} onAddTravel={addTravel} addingTravel={addingTravel} travelError={travelError} />}
          {!travelTab && !gearTab && <Itinerary trip={trip} overview={!itineraryTab} onTripUpdated={(updated) => setTrip((current) => current && current.id === updated.id ? updated : current)} />}
          {!travelTab && !itineraryTab && <Gear trip={trip} overview={!gearTab} />}
          {!travelTab && !itineraryTab && !gearTab && <section className={mergeClasses(styles.panel, styles.keyDates)} aria-labelledby="key-dates-title">
            <div className={styles.sectionHeader}><h2 id="key-dates-title">Key Dates</h2></div>
            <div className={styles.strip}>
              <div><span className={styles.stripLabel}>Arrive</span><strong>{trip.arriveDate ? formatRaceDate(trip.arriveDate, null) : "Date to be confirmed"}</strong></div>
              <div><span className={styles.stripLabel}>Race day</span><strong>{raceDate}</strong></div>
              <div><span className={styles.stripLabel}>Depart</span><strong>{trip.departDate ? formatRaceDate(trip.departDate, null) : "Date to be confirmed"}</strong></div>
            </div>
          </section>}
          {!travelTab && !itineraryTab && !gearTab && <div className={styles.deleteArea}>
            {confirmingDelete ? <>
              <p>Delete this trip? This can't be undone.{trip.status === "ballot-pending" && " Your tracker entry is kept."}</p>
              <div className={styles.actions}>
                <button className={styles.deleteLink} type="button" disabled={deleting || saving} onClick={() => { void remove(); }}>{deleting ? "Deleting..." : "Delete trip"}</button>
                <button className={styles.link} type="button" disabled={deleting} onClick={() => { setConfirmingDelete(false); setDeleteError(""); }}>Cancel</button>
              </div>
              {deleteError && <p className={styles.error} role="alert">{deleteError}</p>}
            </> : <button className={styles.deleteLink} type="button" onClick={() => setConfirmingDelete(true)}>Delete trip</button>}
          </div>}
        </>}
    </main>
  </div>;
}
