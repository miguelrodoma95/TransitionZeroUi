import { useRef, useState } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { getAuthErrorMessage } from "../../services/authService";
import { dismissResultPrompt, getTrip, recordResult } from "../../services/tripsService";
import type { Trip, TripResult } from "../../services/tripsService";
import { useMyTripsStyles } from "./MyTrips.styles";

export function TripResultPrompt({ trip, onSaved }: { trip: Trip; onSaved: (trip: Trip) => void }) {
  const styles = useMyTripsStyles();
  const [editing, setEditing] = useState(false);
  const [finished, setFinished] = useState(false);
  const [time, setTime] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const busy = useRef(false);
  const save = async (result: TripResult | null, finishTime: string | null) => {
    if (busy.current) return;
    if (result === "finished" && finishTime !== null &&
      !/^(?:[0-9]+:[0-5][0-9]:[0-5][0-9]|[0-5][0-9]:[0-5][0-9])$/.test(finishTime)) {
      setError("Enter a finish time in H:MM:SS or MM:SS format.");
      return;
    }
    busy.current = true; setSaving(true); setError("");
    try {
      onSaved(await recordResult(trip.id, result, finishTime));
      setEditing(false); setFinished(false); setTime("");
    }
    catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { busy.current = false; setSaving(false); }
  };
  const skip = async () => {
    if (busy.current) return;
    busy.current = true; setSaving(true); setError("");
    try {
      await dismissResultPrompt(trip.id);
      onSaved(await getTrip(trip.id));
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { busy.current = false; setSaving(false); }
  };
  const label = trip.result === "finished" ? `Finished${trip.finishTime ? ` · ${trip.finishTime}` : ""}` : trip.result?.toUpperCase();
  if (!trip.result && trip.resultPromptDismissedAt) return null;
  return <div className={styles.resultArea}>
    {trip.result && !editing ? <button type="button" className={mergeClasses(styles.chip, trip.result === "finished" ? styles.result : styles.planning, styles.resultEditor)}
      aria-label={`Edit result: ${label}`} onClick={() => { setEditing(true); setFinished(trip.result === "finished"); setTime(trip.finishTime ?? ""); setError(""); }}>{label}</button> : <>
      <span className={styles.prompt}>{trip.result ? "Edit result" : "How did it go?"}</span>
      <div className={styles.resultButtons}>
        <button type="button" disabled={saving} onClick={() => { setFinished(true); setError(""); }}>Finished</button>
        <button type="button" disabled={saving} onClick={() => { void save("dnf", null); }}>DNF</button>
        <button type="button" disabled={saving} onClick={() => { void save("dns", null); }}>DNS</button>
        {trip.result ? <>
          <button type="button" disabled={saving} onClick={() => { void save(null, null); }}>Clear result</button>
          <button type="button" disabled={saving} onClick={() => { setEditing(false); setError(""); }}>Cancel</button>
        </> : <button type="button" disabled={saving} onClick={() => { void skip(); }}>Skip</button>}
      </div>
      {finished && <form className={styles.timeForm} onSubmit={(event) => { event.preventDefault(); void save("finished", time.trim() || null); }}>
        <label htmlFor={`time-${trip.id}`}>Finish time (optional)</label>
        <div><input id={`time-${trip.id}`} placeholder="H:MM:SS" value={time} disabled={saving} onChange={(event) => setTime(event.target.value)} /><button type="submit" disabled={saving}>Save</button></div>
      </form>}
    </>}
    {error && <p className={styles.error} role="alert">{error}</p>}
  </div>;
}
