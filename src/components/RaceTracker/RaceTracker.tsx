import { useEffect, useId, useRef, useState } from "react";
import type { FormEvent } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { Link } from "react-router-dom";
import { AuthApiError, getAuthErrorMessage } from "../../services/authService";
import { formatEntryWindow, formatResultsDate } from "../../services/raceDates";
import { deleteTrackerEntry, getTrackerEntries, TRACKER_STATUS_LABELS, updateTrackerEntry } from "../../services/trackerService";
import type { TrackerEntry, TrackerStatus } from "../../services/trackerService";
import { orderTrackerEntries } from "../../services/trackerOrder";
import { createTrip, deleteTrip } from "../../services/tripsService";
import { RaceDateLine } from "../RacePicker/RaceDateLine";
import { OfficialSiteLink } from "../RacePicker/OfficialSiteLink";
import { TrackerRowSkeleton } from "../Skeleton/PageSkeletons";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";
import { TravelModeControl } from "../Trip/TravelModeControl";
import { useRaceTrackerStyles } from "./RaceTracker.styles";
import { DateInput } from "../DateInput/DateInput";
import { dateAnchor } from "../DateInput/dateAnchor";

export function RaceTracker() {
  const styles = useRaceTrackerStyles();
  const [entries, setEntries] = useState<TrackerEntry[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    setLoading(true); setError("");
    getTrackerEntries(controller.signal).then((value) => {
      if (!controller.signal.aborted) setEntries(value);
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setError(getAuthErrorMessage(failure));
    }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [retry]);

  const updateRow = (updated: TrackerEntry) => {
    setEntries((current) => current.map((entry) => entry.id === updated.id ? updated : entry));
  };
  const refreshRow = async (id: string) => {
    const latest = await getTrackerEntries();
    const updated = latest.find((entry) => entry.id === id);
    setEntries((current) => updated
      ? current.map((entry) => entry.id === id ? updated : entry)
      : current.filter((entry) => entry.id !== id));
    return updated;
  };
  const ordered = orderTrackerEntries(entries);
  const counts = entries.reduce<Partial<Record<TrackerStatus, number>>>((result, entry) => {
    result[entry.status] = (result[entry.status] ?? 0) + 1;
    return result;
  }, {});

  return <div className={styles.page}><main className={styles.content}>
    <p className={styles.eyebrow}>RACE TRACKER</p>
    <h1 className={styles.title}>Keep track of your <em>races.</em></h1>
    <p className={styles.subtitle}>Track races you're watching or entering. Once you've entered a race, you can plan its trip while you wait for the result.</p>
    {loading ? <TrackerRowSkeleton />
      : error ? <div role="alert"><p>{error}</p><button className={styles.link} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
      : entries.length === 0 ? <div className={styles.empty}><p>You're not tracking any races yet.</p><Link className={styles.button} to="/races">Find a race to track</Link></div>
      : <div className={styles.list}>{ordered.flatMap((entry, index) => [
        ...(index === 0 || ordered[index - 1].status !== entry.status
          ? [<h2 className={styles.groupHeading} key={`heading-${entry.status}`}>{TRACKER_STATUS_LABELS[entry.status]} · {counts[entry.status]}</h2>]
          : []),
        <TrackerRow key={entry.id} entry={entry} onUpdate={updateRow}
          onRemove={() => setEntries((current) => current.filter((item) => item.id !== entry.id))} onRefresh={() => refreshRow(entry.id)} />,
      ])}</div>}
  </main></div>;
}

function TrackerRow({ entry, onUpdate, onRemove, onRefresh }: {
  entry: TrackerEntry;
  onUpdate: (entry: TrackerEntry) => void;
  onRemove: () => void;
  onRefresh: () => Promise<TrackerEntry | undefined>;
}) {
  const styles = useRaceTrackerStyles();
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const [error, setError] = useState("");
  const [existingTripId, setExistingTripId] = useState<string | null>(null);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [prompt, setPrompt] = useState<"got-in" | "didnt-get-in" | null>(null);
  const [showDates, setShowDates] = useState(false);
  const [arrive, setArrive] = useState("");
  const [depart, setDepart] = useState("");
  const [isLocal, setIsLocal] = useState(false);
  const hintId = useId();
  const statusLabelId = useId();
  const hint = entry.status === "entered" ? "You've submitted your entry — waiting for the result."
    : entry.status === "got-in" ? entry.linkedTripId ? "You're in. Your trip is in Planning." : "You're in."
    : null;
  const windowLabel = entry.entryType === "ballot" ? "Ballot"
    : entry.entryType === "qualifying-time" ? "Registration" : null;
  // Chicago's specified display repeats the month even when the window stays within it.
  const repeatWindowMonth = entry.raceId === "run-chicago-marathon";

  const run = async (action: () => Promise<void>) => {
    if (busyRef.current) return;
    busyRef.current = true; setBusy(true); setError(""); setExistingTripId(null);
    try { await action(); }
    catch (failure: unknown) {
      if (failure instanceof AuthApiError && failure.status === 409 && failure.existingTripId) {
        setError("You already have a trip for this race");
        setExistingTripId(failure.existingTripId);
      } else setError(getAuthErrorMessage(failure));
    }
    finally { busyRef.current = false; setBusy(false); }
  };

  const changeStatus = (status: TrackerStatus) => run(async () => {
    const updated = await updateTrackerEntry(entry.id, status);
    onUpdate(updated);
    setPrompt(status === "got-in" && updated.linkedTripId && updated.linkedTripStatus === "planning" ? "got-in"
      : status === "didnt-get-in" && updated.linkedTripId && updated.linkedTripStatus === "ballot-pending" ? "didnt-get-in" : null);
    setShowDates(false);
  });

  const create = (dates?: { arriveDate: string; departDate: string }) => run(async () => {
    try {
      const trip = await createTrip({ trackerEntryId: entry.id, ...dates, ...(isLocal ? { isLocal: true } : {}) });
      onUpdate({ ...entry, linkedTripId: trip.id, linkedTripStatus: trip.status });
      setShowDates(false);
    } catch (failure) {
      if (failure instanceof AuthApiError && failure.status === 409 && !failure.existingTripId) {
        const latest = await onRefresh();
        if (latest?.linkedTripId) { setShowDates(false); return; }
      }
      throw failure;
    }
  });

  const submitDates = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (depart < arrive) { setError("Depart date must be on or after the arrive date."); return; }
    void create({ arriveDate: arrive, departDate: depart });
  };

  return <article className={styles.row}>
    <div className={styles.rowMain}>
      <div className={styles.raceInfo}>
        <h3 className={styles.raceName}>{entry.raceName}</h3>
        <p className={styles.meta}>{entry.city}, {entry.country}</p>
        <RaceDateLine startDate={entry.raceStartDate} endDate={entry.raceEndDate} typicalMonth={entry.typicalMonth} entryType={entry.entryType} />
        {windowLabel && entry.entryOpensAt && entry.entryClosesAt && <p className={styles.meta}>
          {windowLabel} · {formatEntryWindow(entry.entryOpensAt, entry.entryClosesAt, repeatWindowMonth)}
        </p>}
        {entry.status === "entered" && entry.resultsDate && <p className={styles.meta}>Results {formatResultsDate(entry.resultsDate)}</p>}
        <OfficialSiteLink url={entry.officialUrl} className={styles.officialSite} />
      </div>
      <div className={styles.rowActions}>
        <div className={styles.statusLabel}><span id={statusLabelId}>Entry status</span>
          <SharedDropdown value={entry.status} disabled={busy} labelledBy={statusLabelId} describedBy={hint ? hintId : undefined}
            className={styles.statusDropdown} options={(Object.keys(TRACKER_STATUS_LABELS) as TrackerStatus[]).map((status) => ({ value: status, label: TRACKER_STATUS_LABELS[status] }))}
            onChange={(status) => { void changeStatus(status); }} />
        </div>
        {entry.linkedTripId ? <Link className={styles.button} to={`/trips/${encodeURIComponent(entry.linkedTripId)}`}>Open trip</Link>
          : (entry.status === "entered" || entry.status === "got-in") && <button className={styles.button} type="button" disabled={busy} onClick={() => {
              if (entry.raceStartDate || isLocal) void create(); else setShowDates(true);
            }}>Create trip</button>}
        {!confirmDelete && <button className={mergeClasses(styles.link, styles.delete)} type="button" disabled={busy} onClick={() => { setConfirmDelete(true); setError(""); }}>Remove</button>}
      </div>
    </div>
    {(hint || (entry.linkedTripId && entry.linkedTripStatus)) && <div className={styles.statusNotes}>
      {hint && <p className={styles.statusDetail} id={hintId}>{hint}</p>}
      {entry.linkedTripId && entry.linkedTripStatus && <p className={styles.statusDetail}>Trip: {entry.linkedTripStatus === "ballot-pending" ? "Ballot pending" : "Planning"}</p>}
    </div>}
    {!entry.linkedTripId && (entry.status === "entered" || entry.status === "got-in") &&
      <TravelModeControl isLocal={isLocal} onChange={(local) => { setIsLocal(local); setShowDates(false); }} disabled={busy} />}
    {showDates && !entry.linkedTripId && <form className={styles.dates} onSubmit={submitDates}>
      <span>Race date to be confirmed — pick your travel dates.</span>
      <div><label htmlFor={`${hintId}-arrive`}>Arrive</label><DateInput id={`${hintId}-arrive`} required value={arrive} anchor={dateAnchor(null, arrive, entry.raceStartDate, entry.typicalMonth)} onChange={setArrive} /></div>
      <div><label htmlFor={`${hintId}-depart`}>Depart</label><DateInput id={`${hintId}-depart`} required min={arrive || undefined} value={depart} anchor={dateAnchor(null, arrive, entry.raceStartDate, entry.typicalMonth)} onChange={setDepart} /></div>
      <button className={styles.button} disabled={busy} type="submit">{busy ? "Creating..." : "Create trip"}</button>
      <button className={styles.link} disabled={busy} type="button" onClick={() => setShowDates(false)}>Cancel</button>
    </form>}
    {prompt === "got-in" && <div className={mergeClasses(styles.detail, styles.success)} role="status">You're in — your trip is now Planning.</div>}
    {prompt === "didnt-get-in" && entry.linkedTripId && <div className={styles.detail}>
      <p>Remove the ballot-pending trip for this race?</p>
      <div className={styles.actions}>
        <button className={mergeClasses(styles.link, styles.delete)} type="button" disabled={busy} onClick={() => { void run(async () => {
          await deleteTrip(entry.linkedTripId!);
          onUpdate({ ...entry, linkedTripId: null, linkedTripStatus: null });
          setPrompt(null);
          await onRefresh();
        }); }}>Remove</button>
        <button className={styles.link} type="button" disabled={busy} onClick={() => setPrompt(null)}>Keep</button>
      </div>
    </div>}
    {confirmDelete && <div className={styles.detail}>
      <p>{entry.linkedTripId ? "Remove this tracker entry? The linked trip will be kept as a regular trip." : "Remove this tracker entry?"}</p>
      <div className={styles.actions}>
        <button className={mergeClasses(styles.link, styles.delete)} type="button" disabled={busy} onClick={() => { void run(async () => { await deleteTrackerEntry(entry.id); onRemove(); }); }}>Remove entry</button>
        <button className={styles.link} type="button" disabled={busy} onClick={() => { setConfirmDelete(false); setError(""); }}>Cancel</button>
      </div>
    </div>}
    {error && <p className={styles.error} role="alert">{error} {existingTripId && <Link to={`/trips/${encodeURIComponent(existingTripId)}`}>Open trip</Link>}</p>}
  </article>;
}
