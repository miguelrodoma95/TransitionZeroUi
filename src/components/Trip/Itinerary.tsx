import { lazy, Suspense, useCallback, useEffect, useRef, useState } from "react";
import type { FormEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { getAuthErrorMessage } from "../../services/authService";
import { getMapPinKey, getMapPins } from "../../services/mapsService";
import type { MapPin, PlaceCandidate } from "../../services/mapsService";
import { deleteItineraryItem, getTimeline, saveItineraryItem } from "../../services/itineraryService";
import type { ItineraryInput, Timeline, TimelineItem, UserTag } from "../../services/itineraryService";
import { updateTrip } from "../../services/tripsService";
import type { Trip } from "../../services/tripsService";
import { ConfirmationChip } from "../ConfirmationChip/ConfirmationChip";
import { localToday } from "./tripDates";
import { useTripStyles } from "./Trip.styles";
import { LocationPicker, pickedCoordinates } from "./LocationPicker";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";
import { DateInput } from "../DateInput/DateInput";
import { dateAnchor } from "../DateInput/dateAnchor";

const tags: { value: UserTag; label: string }[] = [
  { value: "travel", label: "Travel" }, { value: "lodging", label: "Lodging" },
  { value: "packet-pickup", label: "Packet pickup" }, { value: "gear-check", label: "Gear check" },
  { value: "dining", label: "Dining" }, { value: "tourism", label: "Tourism" },
  { value: "spectator-spot", label: "Spectator spot" },
];

function formatDate(value: string, year = false) {
  const [y, m, d] = value.split("-").map(Number);
  const date = new Date(Date.UTC(y, m - 1, d));
  return `${["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"][date.getUTCDay()]} ${d} ${["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"][m - 1]}${year ? ` ${y}` : ""}`;
}
function optional(value: FormDataEntryValue | null) { return String(value ?? "").trim() || null; }
function tagLabel(tag: UserTag | "race") { return tag === "race" ? "Race" : tags.find((entry) => entry.value === tag)?.label; }

type Editing = { date: string; item?: TimelineItem };
type ErrorField = "title" | "date" | "startTime" | "endTime" | "tag";
type FieldErrors = Partial<Record<ErrorField, string>>;

function isErrorField(name: string): name is ErrorField {
  return name === "title" || name === "date" || name === "startTime" || name === "endTime" || name === "tag";
}

function focusField(field: HTMLElement | null) {
  if (!field) return;
  field.focus({ preventScroll: true });
  field.scrollIntoView({ behavior: "smooth", block: "center" });
}

const ItineraryMap = lazy(() => import("./ItineraryMap").then(({ ItineraryMap: component }) => ({ default: component })));

function getTimelinePinKey(item: TimelineItem): string | null {
  if (item.kind === "race") return "race:race";
  if (item.kind === "custom" && item.sourceId) return `item:${item.sourceId}`;
  if (item.kind === "lodging-checkin" && item.sourceId) return `lodging:${item.sourceId}`;
  return null;
}

function getPinRowKey(pin: MapPin): string {
  if (pin.kind === "race") return "race-race";
  return `${pin.kind === "item" ? "custom" : "lodging-checkin"}-${pin.sourceId}`;
}

export function Itinerary({ trip, overview, onTripUpdated }: { trip: Trip; overview: boolean; onTripUpdated: (trip: Trip) => void }) {
  const styles = useTripStyles();
  const navigate = useNavigate();
  const [timeline, setTimeline] = useState<Timeline | null>(null);
  const [error, setError] = useState("");
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({});
  const [revision, setRevision] = useState(0);
  const [editing, setEditing] = useState<Editing | null>(null);
  const [confirming, setConfirming] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [pins, setPins] = useState<MapPin[] | null>(null);
  const [mapUnavailable, setMapUnavailable] = useState(false);
  const [mobileView, setMobileView] = useState<"list" | "map">("list");
  const [selectedPinKey, setSelectedPinKey] = useState<string | null>(null);
  const [preview, setPreview] = useState<PlaceCandidate | null>(null);
  const [addingDates, setAddingDates] = useState(false);
  const [arrive, setArrive] = useState("");
  const [depart, setDepart] = useState("");
  const [dateError, setDateError] = useState("");
  const [savingDates, setSavingDates] = useState(false);
  const savingDatesRef = useRef(false);
  const rowRefs = useRef(new Map<string, HTMLDivElement>());

  useEffect(() => {
    const controller = new AbortController();
    setTimeline(null); setError("");
    getTimeline(trip.id, controller.signal)
      .then((value) => { if (!controller.signal.aborted) setTimeline(value); })
      .catch((failure: unknown) => { if (!controller.signal.aborted) setError(getAuthErrorMessage(failure)); });
    return () => controller.abort();
  }, [trip.id, trip.arriveDate, trip.departDate, revision]);

  useEffect(() => {
    if (overview) return;
    const controller = new AbortController();
    setPins(null); setMapUnavailable(false); setMobileView("list"); setSelectedPinKey(null);
    getMapPins(trip.id, controller.signal)
      .then((value) => { if (!controller.signal.aborted) setPins(value); })
      .catch(() => {
        if (!controller.signal.aborted) {
          setMapUnavailable(true);
          setMobileView("list");
        }
      });
    return () => controller.abort();
  }, [trip.id, overview, revision]);

  const markMapUnavailable = useCallback(() => {
    setMapUnavailable(true);
    setMobileView("list");
  }, []);
  const selectPin = useCallback((pin: MapPin) => {
    setSelectedPinKey(getMapPinKey(pin));
    setMobileView("list");
  }, []);
  const startEditing = (next: Editing) => {
    if (editing?.date !== next.date || editing?.item?.sourceId !== next.item?.sourceId) setPreview(null);
    setEditing(next); setConfirming(null); setError(""); setFieldErrors({});
  };

  useEffect(() => {
    if (!selectedPinKey || !pins) return;
    const pin = pins.find((candidate) => getMapPinKey(candidate) === selectedPinKey);
    if (pin) rowRefs.current.get(getPinRowKey(pin))?.scrollIntoView({ behavior: "smooth", block: "center" });
  }, [selectedPinKey, pins, timeline]);

  const save = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!editing || busy) return;
    const formElement = event.currentTarget;
    const form = new FormData(formElement);
    const tagValue = optional(form.get("tag"));
    const tag = tags.find((entry) => entry.value === tagValue)?.value ?? null;
    const input: ItineraryInput = {
      title: String(form.get("title") ?? ""), date: String(form.get("date") ?? ""),
      startTime: optional(form.get("startTime")), endTime: optional(form.get("endTime")),
      tag, location: optional(form.get("location")), details: optional(form.get("details")), ...pickedCoordinates(form),
    };
    const errors: FieldErrors = {};
    if (tagValue !== null && tag === null) errors.tag = "Select a valid tag.";
    if (input.endTime && (!input.startTime || input.endTime < input.startTime))
      errors.endTime = "End time requires a start time and must not be earlier than it.";
    setFieldErrors(errors); setError("");
    if (errors.endTime || errors.tag) {
      focusField(formElement.querySelector(errors.endTime ? "#itinerary-endTime" : "#itinerary-tag"));
      return;
    }
    setBusy(true);
    try {
      await saveItineraryItem(trip.id, input, editing.item?.sourceId ?? undefined);
      setEditing(null); setPreview(null); setRevision((value) => value + 1);
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };
  const remove = async () => {
    if (!confirming || busy) return;
    setBusy(true); setError("");
    try {
      await deleteItineraryItem(trip.id, confirming);
      setConfirming(null); setRevision((value) => value + 1);
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };

  const saveDates = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (savingDatesRef.current) return;
    if (!arrive || !depart || depart < arrive) { setDateError("Depart date must be on or after the arrive date."); return; }
    savingDatesRef.current = true; setSavingDates(true); setDateError("");
    try {
      const updated = await updateTrip(trip.id, { arriveDate: arrive, departDate: depart });
      onTripUpdated(updated);
      setAddingDates(false);
    } catch (failure: unknown) { setDateError(getAuthErrorMessage(failure)); }
    finally { savingDatesRef.current = false; setSavingDates(false); }
  };

  if (!overview && trip.arriveDate === null && trip.departDate === null) return <section className={styles.panel}>
    <h2>Itinerary</h2>
    <p className={styles.note}>No dates yet — this race's date isn't announced yet</p>
    {!addingDates ? <button className={styles.button} type="button" onClick={() => setAddingDates(true)}>Add dates</button>
      : <form className={mergeClasses(styles.fields, styles.editForm)} onSubmit={(event) => { void saveDates(event); }}>
        <div className={styles.dateFields}>
          <div className={styles.field}><label htmlFor="itinerary-arrive">Arrive</label><DateInput id="itinerary-arrive" required value={arrive} anchor={dateAnchor(null, trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} onChange={setArrive} /></div>
          <div className={styles.field}><label htmlFor="itinerary-depart">Depart</label><DateInput id="itinerary-depart" required min={arrive || undefined} value={depart} anchor={dateAnchor(null, arrive || trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} onChange={setDepart} /></div>
        </div>
        {dateError && <p className={styles.error} role="alert">{dateError}</p>}
        <div className={styles.actions}><button className={styles.button} type="submit" disabled={savingDates}>{savingDates ? "Saving..." : "Save"}</button><button className={styles.link} type="button" disabled={savingDates} onClick={() => { setAddingDates(false); setDateError(""); }}>Cancel</button></div>
      </form>}
  </section>;

  if (!timeline) return error ? <div role="alert">{error} <button type="button" className={styles.link} onClick={() => setRevision((value) => value + 1)}>Try again</button></div> : <p role="status">Loading itinerary...</p>;
  const allItems = timeline.days.flatMap((day) => day.items);
  const today = localToday();
  const next = allItems.reduce<TimelineItem | undefined>((best, item) => {
    if (item.date < today) return best;
    if (!best) return item;
    if (item.date !== best.date) return item.date < best.date ? item : best;
    return (item.startTime ?? "24:00") < (best.startTime ?? "24:00") ? item : best;
  }, undefined);
  const summary = next ?? allItems[allItems.length - 1];
  if (overview) return <section className={mergeClasses(styles.panel, styles.travelSection)}>
    <div className={styles.sectionHeader}><h2>Itinerary</h2><Link className={styles.link} to={`/trips/${trip.id}/itinerary`}>View</Link></div>
    <p className={styles.note}>{summary ? `${next ? "Next" : "Last"}: ${summary.title} · ${formatDate(summary.date)}${summary.startTime ? `, ${summary.startTime}` : ""}` : "Nothing planned yet"}</p>
  </section>;

  const field = (label: string, name: keyof ItineraryInput, value: string | null | undefined, type = "text", required = false) =>
    <div className={styles.field}><label htmlFor={`itinerary-${name}`}>{label}</label>{type === "date"
      ? <DateInput id={`itinerary-${name}`} name={name} required={required} defaultValue={value} min={trip.arriveDate ?? undefined} max={trip.departDate ?? undefined} anchor={dateAnchor(null, trip.arriveDate, trip.raceStartDate, trip.typicalMonth)} invalid={isErrorField(name) && Boolean(fieldErrors[name])} describedBy={isErrorField(name) && fieldErrors[name] ? `itinerary-${name}-error` : undefined} onChange={() => setFieldErrors((current) => { const next = { ...current }; delete next.date; return next; })} />
      : <input id={`itinerary-${name}`} name={name} type={type} required={required} defaultValue={value ?? ""} aria-invalid={isErrorField(name) && fieldErrors[name] ? true : undefined} aria-describedby={isErrorField(name) && fieldErrors[name] ? `itinerary-${name}-error` : undefined} />}
      {isErrorField(name) && fieldErrors[name] && <p id={`itinerary-${name}-error`} className={styles.error} role="alert">{fieldErrors[name]}</p>}
    </div>;
  const form = (edit: Editing) => <form key={edit.item?.sourceId ?? `new-${edit.date}`} className={mergeClasses(styles.fields, styles.editForm)} onSubmit={(event) => { void save(event); }} onInvalid={(event) => {
    const target = event.target;
    if (!(target instanceof HTMLInputElement || target instanceof HTMLSelectElement) || !isErrorField(target.name)) return;
    event.preventDefault();
    setError("");
    setFieldErrors((current) => ({ ...current, [target.name]: target.validationMessage }));
    focusField(event.currentTarget.querySelector("input:invalid, select:invalid"));
  }} onInput={(event) => {
    const target = event.target;
    if (!(target instanceof HTMLInputElement || target instanceof HTMLSelectElement) || !isErrorField(target.name)) return;
    const name = target.name;
    setFieldErrors((current) => {
      const next = { ...current };
      delete next[name];
      if (name === "startTime") delete next.endTime;
      return next;
    });
  }}>
    {field("Title", "title", edit.item?.title, "text", true)}
    {field("Date", "date", edit.item?.date ?? edit.date, "date", true)}
    <div className={styles.dateFields}>{field("Start time (optional)", "startTime", edit.item?.startTime, "time")}{field("End time (optional)", "endTime", edit.item?.endTime, "time")}</div>
    <div className={styles.field}><label htmlFor="itinerary-tag">Tag (optional)</label><SharedDropdown id="itinerary-tag" name="tag" defaultValue={edit.item?.tag ?? ""} invalid={Boolean(fieldErrors.tag)} describedBy={fieldErrors.tag ? "itinerary-tag-error" : undefined} options={[{ value: "", label: "No tag" }, ...tags]} />{fieldErrors.tag && <p id="itinerary-tag-error" className={styles.error} role="alert">{fieldErrors.tag}</p>}</div>
    <LocationPicker tripId={trip.id} id="itinerary-location" name="location" label="Location (optional)" initialValue={edit.item?.location} onPick={setPreview} />
    {edit.item?.geocodeStatus === "unresolved" && <p className={styles.note}>Address not found — no map pin.</p>}
    <div className={styles.field}><label htmlFor="itinerary-details">Details (optional)</label><textarea id="itinerary-details" name="details" defaultValue={edit.item?.details ?? ""} /></div>
    <div className={styles.actions}><button className={styles.button} type="submit" disabled={busy}>{busy ? "Saving..." : "Save"}</button><button className={styles.link} type="button" disabled={busy} onClick={() => { setEditing(null); setPreview(null); setError(""); setFieldErrors({}); }}>Cancel</button></div>
  </form>;

  return <>
    {!mapUnavailable && <div className={styles.itineraryToggle} role="group" aria-label="Itinerary view">
      <button type="button" className={mergeClasses(styles.itineraryToggleButton, mobileView === "list" && styles.itineraryToggleButtonActive)} aria-pressed={mobileView === "list"} onClick={() => setMobileView("list")}>List</button>
      <button type="button" className={mergeClasses(styles.itineraryToggleButton, mobileView === "map" && styles.itineraryToggleButtonActive)} aria-pressed={mobileView === "map"} onClick={() => setMobileView("map")}>Map</button>
    </div>}
    {mapUnavailable && <p role="status" className={styles.itineraryMapFailure}>Map unavailable right now</p>}
    <div className={mergeClasses(styles.itineraryLayout, mapUnavailable && styles.itineraryLayoutUnavailable)}>
      <div className={mergeClasses(styles.itineraryListPane, mobileView === "list" && styles.itineraryListActive)}>
        {error && <p role="alert" className={styles.error}>{error}</p>}
        {timeline.days.length === 0 && <section className={styles.panel}>
          <div className={styles.sectionHeader}><h2>Itinerary</h2><button type="button" className={styles.link} onClick={() => startEditing({ date: "" })}>+ Add</button></div>
          {editing && !editing.item && form(editing)}
        </section>}
        {timeline.days.map((day) => <section key={day.date} className={mergeClasses(styles.panel, styles.itineraryDay)}>
          <div className={styles.sectionHeader}><div className={styles.itineraryTitle}><h2>{formatDate(day.date, true)}</h2>{day.items.some((item) => item.kind === "race") && <span className={styles.dayMarker}>Race day</span>}</div><button type="button" className={styles.link} onClick={() => startEditing({ date: day.date })}>+ Add</button></div>
          {day.items.map((item) => {
            const anchor = item.kind !== "custom" && item.kind !== "race";
            const id = item.sourceId;
            const pinKey = getTimelinePinKey(item);
            const hasPin = pinKey !== null && pins?.some((pin) => getMapPinKey(pin) === pinKey);
            const rowKey = `${item.kind}-${id ?? "race"}`;
            return <div key={rowKey} ref={(element) => {
              if (element) rowRefs.current.set(rowKey, element);
              else rowRefs.current.delete(rowKey);
            }} className={mergeClasses(styles.itineraryRow, anchor && styles.anchorRow, hasPin && styles.mapSelectableRow, hasPin && selectedPinKey === pinKey && styles.mapSelectedRow)} onClick={(event) => {
              const target = event.target as HTMLElement;
              if (target.closest("a, button, input, select, textarea")) return;
              if (hasPin && pinKey) {
                setSelectedPinKey(pinKey);
                return;
              }
              if (anchor) navigate(`/trips/${trip.id}/travel`);
            }}>
              {item.startTime && <span className={styles.itineraryTime}>{item.startTime}{item.endTime && ` – ${item.endTime}`}</span>}
              <div className={styles.itineraryTitle}>{anchor && !hasPin ? <Link className={styles.link} to={`/trips/${trip.id}/travel`}>{item.title}</Link> : <strong>{item.title}</strong>}{item.tag && <span className={mergeClasses(styles.pill, item.tag === "race" && styles.racePill)}>{tagLabel(item.tag)}</span>}</div>
              {item.location && <p>{item.location}</p>}{item.details && <p>{item.details}</p>}{item.confirmationCode && <ConfirmationChip code={item.confirmationCode} />}
              {item.kind === "custom" && id && (confirming === id
                ? <div className={styles.actions}><span>Delete this entry?</span><button type="button" className={styles.deleteLink} disabled={busy} onClick={() => { void remove(); }}>Delete</button><button type="button" className={styles.link} disabled={busy} onClick={() => setConfirming(null)}>Cancel</button></div>
                : <div className={styles.actions}><button type="button" className={styles.link} onClick={() => startEditing({ date: day.date, item })}>Edit</button><button type="button" className={styles.deleteLink} onClick={() => { setConfirming(id); setEditing(null); setPreview(null); setError(""); setFieldErrors({}); }}>Remove</button></div>)}
              {editing?.item?.sourceId === id && editing.item?.kind === "custom" && form(editing)}
            </div>;
          })}
          {editing?.date === day.date && !editing.item && form(editing)}
        </section>)}
      </div>
      {!mapUnavailable && <aside className={mergeClasses(styles.itineraryMapPane, mobileView === "map" && styles.itineraryMapActive)}>
        {pins === null
          ? <p role="status" className={styles.note}>Loading map...</p>
          : pins.length === 0 && !preview
            ? <p className={styles.mapEmpty}>Nothing to show on the map yet — add a lodging address or an item location and it will appear here.</p>
            : <Suspense fallback={<p role="status" className={styles.note}>Loading map...</p>}>
              <ItineraryMap pins={pins} preview={preview} selectedPinKey={selectedPinKey} onSelectPin={selectPin} onUnavailable={markMapUnavailable} />
            </Suspense>}
      </aside>}
    </div>
  </>;
}
