import { useState } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { getAuthErrorMessage } from "../../services/authService";
import { recordResult } from "../../services/tripsService";
import type { Trip, TripResult } from "../../services/tripsService";
import { useMyTripsStyles } from "./MyTrips.styles";

export function TripResultPrompt({ trip, onSaved }: { trip: Trip; onSaved: (trip: Trip) => void }) {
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
  return <div className={styles.resultArea}>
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
  </div>;
}
