import { useEffect, useRef, useState } from "react";
import { searchPlaces } from "../../services/mapsService";
import type { PlaceCandidate } from "../../services/mapsService";
import { useTripStyles } from "./Trip.styles";

export function pickedCoordinates(form: FormData): { latitude: number; longitude: number } | Record<string, never> {
  if (!form.has("latitude") || !form.has("longitude")) return {};
  return { latitude: Number(form.get("latitude")), longitude: Number(form.get("longitude")) };
}

export function LocationPicker({ tripId, id, name, label, initialValue, useAddress, onPick }: {
  tripId: string; id: string; name: string; label: string; initialValue?: string | null; useAddress?: boolean;
  onPick?: (candidate: PlaceCandidate | null) => void;
}) {
  const styles = useTripStyles();
  const [value, setValue] = useState(initialValue ?? "");
  const [query, setQuery] = useState("");
  const [picked, setPicked] = useState<PlaceCandidate | null>(null);
  const [candidates, setCandidates] = useState<PlaceCandidate[]>([]);
  const [open, setOpen] = useState(false);
  const firstOption = useRef<HTMLButtonElement>(null);
  const listId = `${id}-places`;

  useEffect(() => {
    const text = query.trim();
    if (text.length < 3) { setCandidates([]); return; }
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      void searchPlaces(tripId, text, controller.signal)
        .then((results) => {
          if (!controller.signal.aborted) {
            setCandidates(results.filter((item) => useAddress ? Boolean(item.address) : Boolean(item.name || item.address)));
            setOpen(true);
          }
        })
        .catch(() => { if (!controller.signal.aborted) setCandidates([]); });
    }, 300);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [tripId, query, useAddress]);

  const choose = (candidate: PlaceCandidate) => {
    setValue((useAddress ? candidate.address : candidate.name || candidate.address) ?? "");
    setPicked(candidate); setQuery(""); setCandidates([]); setOpen(false);
    onPick?.(candidate);
  };
  const visible = open && candidates.length > 0;
  return <div className={styles.field} onBlur={(event) => {
    if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false);
  }}>
    <label htmlFor={id}>{label}</label>
    <div className={styles.locationPicker}>
      <input id={id} name={name} value={value} role="combobox" aria-autocomplete="list"
        aria-expanded={visible} aria-controls={listId} autoComplete="off"
        onChange={(event) => { setValue(event.target.value); setPicked(null); onPick?.(null); setCandidates([]); setQuery(event.target.value); }}
        onFocus={() => { if (candidates.length) setOpen(true); }}
        onKeyDown={(event) => {
          if (event.key === "Escape") setOpen(false);
          if (event.key === "ArrowDown" && visible) { event.preventDefault(); firstOption.current?.focus(); }
        }} />
      {visible && <ul id={listId} role="listbox" className={styles.locationSuggestions}>
        {candidates.map((candidate, index) => <li key={`${candidate.latitude}-${candidate.longitude}-${index}`} role="option" aria-selected="false">
          <button ref={index === 0 ? firstOption : undefined} type="button" onClick={() => choose(candidate)}
            onKeyDown={(event) => { if (event.key === "Escape") { setOpen(false); document.getElementById(id)?.focus(); } }}>
            <strong>{candidate.name || candidate.address}</strong>
            {candidate.address && <span>{candidate.address}</span>}
          </button>
        </li>)}
      </ul>}
    </div>
    {picked && <><input type="hidden" name="latitude" value={picked.latitude} /><input type="hidden" name="longitude" value={picked.longitude} /></>}
  </div>;
}
