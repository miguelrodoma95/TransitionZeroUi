import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { getAuthErrorMessage } from "../../services/authService";
import { saveHomeAirport } from "../../services/profileService";
import { deleteItem, getCrew, getLodging, getTravel, saveItem } from "../../services/travelService";
import type { CrewMember, Lodging, LodgingInput, TravelInput, TravelSegment } from "../../services/travelService";
import type { AthleteProfile } from "../../types";
import { ConfirmationChip } from "../ConfirmationChip/ConfirmationChip";
import { useTripStyles } from "./Trip.styles";
import { LocationPicker, pickedCoordinates } from "./LocationPicker";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";
import { DateInput } from "../DateInput/DateInput";

type Collections = { travel: TravelSegment[]; lodging: Lodging[]; crew: CrewMember[] };
type Collection = keyof Collections;
type Editing = { collection: Collection; id?: string };

function formatDate(value: string) {
  const [year, month, day] = value.slice(0, 10).split("-").map(Number);
  const weekday = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"][new Date(Date.UTC(year, month - 1, day)).getUTCDay()];
  const months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
  return `${weekday} ${day} ${months[month - 1]}`;
}
function formatDateTime(value: string) { return `${formatDate(value)}, ${value.slice(11, value.slice(17, 19) === "00" ? 16 : 19)}`; }
function timeValue(value: string) { return value.length === 16 ? `${value}:00` : value; }
function optional(value: FormDataEntryValue | null) { return String(value ?? "").trim() || null; }
function localNow() {
  const now = new Date();
  const pad = (value: number) => String(value).padStart(2, "0");
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}T${pad(now.getHours())}:${pad(now.getMinutes())}:${pad(now.getSeconds())}`;
}

export function TravelDetails({ tripId, dateAnchor, overview, profile, onProfileChange, isLocal, onAddTravel, addingTravel, travelError }: {
  tripId: string; dateAnchor: string; overview: boolean; profile: AthleteProfile; onProfileChange: (profile: AthleteProfile) => void;
  isLocal: boolean; onAddTravel: () => Promise<void>; addingTravel: boolean; travelError: string;
}) {
  const styles = useTripStyles();
  const [data, setData] = useState<Collections | null>(null);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [revision, setRevision] = useState(0);
  const [editing, setEditing] = useState<Editing | null>(null);
  const [confirming, setConfirming] = useState<Editing | null>(null);
  const [type, setType] = useState<TravelInput["type"]>("flight");
  const [fromLocation, setFromLocation] = useState("");
  const [fromEdited, setFromEdited] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    const controller = new AbortController();
    setData(null); setError("");
    Promise.all([getTravel(tripId, controller.signal), getLodging(tripId, controller.signal), getCrew(tripId, controller.signal)])
      .then(([travel, lodging, crew]) => { if (!controller.signal.aborted) setData({ travel, lodging, crew }); })
      .catch((failure: unknown) => { if (!controller.signal.aborted) setError(getAuthErrorMessage(failure)); });
    return () => controller.abort();
  }, [tripId, revision]);
  useEffect(() => {
    if (!overview && data && window.location.hash === "#crew")
      document.getElementById("crew")?.scrollIntoView();
  }, [data, overview]);

  const begin = (collection: Collection, id?: string) => {
    setError(""); setNotice(""); setConfirming(null); setEditing({ collection, id });
    if (collection === "travel") {
      const item = data?.travel.find((entry) => entry.id === id);
      setType(item?.type ?? "flight");
      setFromLocation(item?.fromLocation ?? profile.homeAirport ?? "");
      setFromEdited(false);
    }
  };
  const save = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!editing || busy) return;
    const form = new FormData(event.currentTarget);
    const { collection, id } = editing;
    let input: TravelInput | LodgingInput | { name: string };
    if (collection === "travel") {
      input = {
        type, carrier: type === "drive" ? null : optional(form.get("carrier")),
        number: type === "drive" ? null : optional(form.get("number")),
        fromLocation: String(form.get("fromLocation") ?? ""), toLocation: String(form.get("toLocation") ?? ""),
        departAt: timeValue(String(form.get("departAt") ?? "")), arriveAt: timeValue(String(form.get("arriveAt") ?? "")),
        confirmationCode: optional(form.get("confirmationCode")),
      };
    } else if (collection === "lodging") {
      input = {
        name: String(form.get("name") ?? ""), address: optional(form.get("address")),
        checkIn: String(form.get("checkIn") ?? ""), checkOut: String(form.get("checkOut") ?? ""),
        freeCancellationUntil: optional(form.get("freeCancellationUntil")), confirmationCode: optional(form.get("confirmationCode")), ...pickedCoordinates(form),
      };
    } else input = { name: String(form.get("name") ?? "") };
    setBusy(true); setError(""); setNotice("");
    try {
      await saveItem(tripId, collection, input, id);
      setEditing(null); setRevision((value) => value + 1);
      const airport = optional(form.get("homeAirport"));
      if (collection === "travel" && type === "flight" && airport && profile.homeAirport === null) {
        try { onProfileChange(await saveHomeAirport(profile, airport)); }
        catch (failure: unknown) { setNotice(`Travel saved, but home airport was not saved: ${getAuthErrorMessage(failure)}`); }
      }
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };
  const remove = async () => {
    if (!confirming?.id || busy) return;
    setBusy(true); setError("");
    try {
      await deleteItem(tripId, confirming.collection, confirming.id);
      setConfirming(null); setRevision((value) => value + 1);
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };

  if (!data) return error ? <div role="alert">{error} <button type="button" className={styles.link} onClick={() => setRevision((value) => value + 1)}>Try again</button></div> : <p role="status">Loading travel details...</p>;
  const nextSegment = data.travel.find((item) => item.departAt >= localNow()) ?? data.travel[0];
  if (overview) return <div className={styles.cards}>
    <section className={styles.panel}>
      <div className={styles.sectionHeader}><h2>Travel &amp; Lodging</h2>{!isLocal && <Link className={styles.link} to={`/trips/${tripId}/travel`}>View</Link>}</div>
      {isLocal ? <><p className={styles.note}>Local race — no travel planned.</p>
        <button className={styles.link} type="button" disabled={addingTravel} onClick={() => { void onAddTravel(); }}>{addingTravel ? "Saving..." : "+ Add travel"}</button>
        {travelError && <p role="alert" className={styles.error}>{travelError}</p>}
      </> : <>
      {!data.travel.length && !data.lodging.length && <p className={styles.note}>Nothing added yet</p>}
      {nextSegment && <p>{capitalize(nextSegment.type)} · {nextSegment.fromLocation} → {nextSegment.toLocation} · {formatDateTime(nextSegment.departAt)}</p>}
      {data.lodging[0] && <p>{data.lodging[0].name} · Check-in {formatDate(data.lodging[0].checkIn)}</p>}
      </>}
    </section>
    <section className={styles.panel}>
      <div className={styles.sectionHeader}><h2>Crew</h2><Link className={styles.link} to={`/trips/${tripId}/travel#crew`}>View</Link></div>
      <p className={styles.note}>{data.crew.length ? data.crew.map((item) => item.name).join(", ") : "Just you"}</p>
    </section>
  </div>;

  const travelItem = editing?.collection === "travel" ? data.travel.find((item) => item.id === editing.id) : undefined;
  const lodgingItem = editing?.collection === "lodging" ? data.lodging.find((item) => item.id === editing.id) : undefined;
  const crewItem = editing?.collection === "crew" ? data.crew.find((item) => item.id === editing.id) : undefined;
  const controls = (collection: Collection, id: string) => confirming?.collection === collection && confirming.id === id
    ? <div className={styles.actions}><span>Delete this entry?</span><button type="button" className={styles.deleteLink} disabled={busy} onClick={() => { void remove(); }}>Delete</button><button type="button" className={styles.link} disabled={busy} onClick={() => setConfirming(null)}>Cancel</button></div>
    : <div className={styles.actions}><button type="button" className={styles.link} onClick={() => begin(collection, id)}>Edit</button><button type="button" className={styles.deleteLink} onClick={() => setConfirming({ collection, id })}>Remove</button></div>;
  const field = (label: string, name: string, value: string | null | undefined, type = "text", required = false) =>
    <div className={styles.field}><label htmlFor={`travel-${name}`}>{label}</label>{type === "date" || type === "datetime-local"
      ? <DateInput id={`travel-${name}`} name={name} required={required} defaultValue={value} dateTime={type === "datetime-local"} timeLabel={`${label} time`} anchor={dateAnchor} />
      : <input id={`travel-${name}`} name={name} type={type} required={required} defaultValue={value ?? ""} />}</div>;
  const formActions = <div className={styles.actions}><button className={styles.button} type="submit" disabled={busy}>{busy ? "Saving..." : "Save"}</button><button className={styles.link} type="button" disabled={busy} onClick={() => setEditing(null)}>Cancel</button></div>;
  return <div>
    {notice && <p role="alert" className={styles.error}>{notice}</p>}
    {error && <p role="alert" className={styles.error}>{error}</p>}
    <div className={styles.travelGrid}>
    {isLocal ? <section className={`${styles.panel} ${styles.travelSection} ${styles.travelGridTravel}`}>
      <div className={styles.localTravel}>
        <div className={styles.localTravelCopy}>
          <p className={styles.localHeadline}>Local race — no travel planned.</p>
          <p className={styles.note}>Racing close to home? This module stays out of the way. Staying near the start, or heading in the night before? Add travel whenever that changes — the trip becomes a travel trip, with this module in its usual form.</p>
        </div>
        <button className={styles.localTravelButton} type="button" disabled={addingTravel} onClick={() => { void onAddTravel(); }}>{addingTravel ? "Saving..." : "Add travel"}</button>
      </div>
      {travelError && <p role="alert" className={styles.error}>{travelError}</p>}
    </section> : <>
    <section className={`${styles.panel} ${styles.travelSection} ${styles.travelGridTravel}`}>
      <div className={styles.sectionHeader}><h2>Travel</h2><button className={styles.link} type="button" onClick={() => begin("travel")}>+ Add travel</button></div>
      {!data.travel.length && <p className={styles.note}>No travel added yet.</p>}
      <div className={styles.rows}>{data.travel.map((item) => <div key={item.id} className={styles.row}>
        <strong>{capitalize(item.type)}{item.carrier && ` · ${item.carrier}`}{item.number && ` ${item.number}`}</strong>
        <p>{item.fromLocation} → {item.toLocation}</p><p>{formatDateTime(item.departAt)} → {formatDateTime(item.arriveAt)}</p>
        {item.confirmationCode && <ConfirmationChip code={item.confirmationCode} />}{controls("travel", item.id)}
      </div>)}</div>
      {editing?.collection === "travel" && <form key={editing.id ?? "new-travel"} className={`${styles.fields} ${styles.editForm}`} onSubmit={(event) => { void save(event); }}>
        <div className={styles.field}><label htmlFor="travel-type">Type</label><SharedDropdown id="travel-type" value={type} onChange={(next) => {
          if (!editing.id && !fromEdited && (type === "ferry" || next === "ferry")) setFromLocation(next === "ferry" ? "" : profile.homeAirport ?? "");
          setType(next);
        }} options={[{ value: "flight", label: "Flight" }, { value: "train", label: "Train" }, { value: "drive", label: "Drive" }, { value: "ferry", label: "Ferry" }]} /></div>
        {type !== "drive" && <div className={styles.dateFields}>{field(type === "ferry" ? "Operator (optional)" : "Carrier (optional)", "carrier", travelItem?.carrier)}{field("Number (optional)", "number", travelItem?.number)}</div>}
        <div className={styles.dateFields}><div className={styles.field}><label htmlFor="travel-from">{type === "ferry" ? "From terminal" : "From"}</label><input id="travel-from" name="fromLocation" required value={fromLocation} onChange={(event) => { setFromLocation(event.target.value); setFromEdited(true); }} /></div>{field(type === "ferry" ? "To terminal" : "To", "toLocation", travelItem?.toLocation, "text", true)}</div>
        <div className={styles.dateFields}>{field("Depart", "departAt", travelItem?.departAt, "datetime-local", true)}{field("Arrive", "arriveAt", travelItem?.arriveAt, "datetime-local", true)}</div>
        {field("Confirmation code (optional)", "confirmationCode", travelItem?.confirmationCode)}
        {type === "flight" && !editing.id && profile.homeAirport === null && field("Home airport (optional) — we'll prefill departures", "homeAirport", "")}
        {formActions}
      </form>}
    </section>
    <section className={`${styles.panel} ${styles.travelSection} ${styles.travelGridLodging}`}>
      <div className={styles.sectionHeader}><h2>Lodging</h2><button className={styles.link} type="button" onClick={() => begin("lodging")}>+ Add lodging</button></div>
      {!data.lodging.length && <p className={styles.note}>No lodging added yet.</p>}
      <div className={styles.rows}>{data.lodging.map((item) => <div key={item.id} className={styles.row}>
        <strong>{item.name}</strong>{item.address && <p>{item.address}</p>}<p>{formatDate(item.checkIn)} → {formatDate(item.checkOut)}</p>
        {item.confirmationCode && <ConfirmationChip code={item.confirmationCode} />}{item.freeCancellationUntil && <p>Free cancellation until {formatDate(item.freeCancellationUntil)}</p>}{item.geocodeStatus === "unresolved" && <p className={styles.note}>Address not found — no map pin.</p>}{controls("lodging", item.id)}
      </div>)}</div>
      {editing?.collection === "lodging" && <form key={editing.id ?? "new-lodging"} className={`${styles.fields} ${styles.editForm}`} onSubmit={(event) => { void save(event); }}>
        {field("Name", "name", lodgingItem?.name, "text", true)}<LocationPicker tripId={tripId} id="travel-address" name="address" label="Address (optional)" initialValue={lodgingItem?.address} useAddress />
        <div className={styles.dateFields}>{field("Check-in", "checkIn", lodgingItem?.checkIn, "date", true)}{field("Check-out", "checkOut", lodgingItem?.checkOut, "date", true)}</div>
        {field("Free cancellation until (optional)", "freeCancellationUntil", lodgingItem?.freeCancellationUntil, "date")}{field("Confirmation code (optional)", "confirmationCode", lodgingItem?.confirmationCode)}{formActions}
      </form>}
    </section>
    </>}
    <section id="crew" className={`${styles.panel} ${styles.travelSection} ${styles.travelGridCrew}`}>
      <div className={styles.sectionHeader}><h2>Crew</h2><button className={styles.link} type="button" onClick={() => begin("crew")}>+ Add a name</button></div>
      {!data.crew.length && <p className={styles.note}>No crew added yet.</p>}
      <div className={styles.rows}>{data.crew.map((item) => <div key={item.id} className={styles.row}><strong>{item.name}</strong>{controls("crew", item.id)}</div>)}</div>
      {editing?.collection === "crew" && <form key={editing.id ?? "new-crew"} className={`${styles.fields} ${styles.editForm}`} onSubmit={(event) => { void save(event); }}>
        {field("Name", "name", crewItem?.name, "text", true)}{formActions}
      </form>}
    </section>
    </div>
  </div>;
}

function capitalize(value: string) { return value.charAt(0).toUpperCase() + value.slice(1); }
