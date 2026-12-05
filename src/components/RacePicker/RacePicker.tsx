import { useEffect, useRef, useState } from "react";
import { LoaderCircle, Search, X } from "lucide-react";
import { mergeClasses } from "@fluentui/react-components";
import { getRaces } from "../../services/raceCatalog";
import type { RaceDiscipline, RaceDistanceClass, RaceEvent } from "../../services/raceCatalog";
import { getTrips } from "../../services/tripsService";
import type { Trip } from "../../services/tripsService";
import { useRacePickerStyles } from "./RacePicker.styles";
import { Skeleton } from "../Skeleton/Skeleton";
import { RaceDateLine } from "./RaceDateLine";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";

export type RaceIntent = "plan" | "track";
export interface RacePickerProps {
  variant: "onboarding" | "dashboard";
  onSelect: (raceId: string, intent: RaceIntent) => void | Promise<void>;
  onOpenTrip: (tripId: string) => void | Promise<void>;
}

const filters: { value: RaceDiscipline | null; label: string }[] = [
  { value: null, label: "All" }, { value: "cycling", label: "Cycling" },
  { value: "hyrox", label: "HYROX" }, { value: "run", label: "Run" },
  { value: "swim", label: "Swim" }, { value: "triathlon", label: "Triathlon" },
];
const distances: Record<Exclude<RaceDiscipline, "hyrox">, { value: RaceDistanceClass; label: string }[]> = {
  run: [{ value: "5k", label: "5K" }, { value: "10k", label: "10K" },
    { value: "half", label: "Half" }, { value: "marathon", label: "Marathon" }, { value: "ultra", label: "Ultra" }],
  triathlon: [{ value: "sprint", label: "Sprint" }, { value: "olympic", label: "Olympic" },
    { value: "70.3", label: "70.3" }, { value: "full", label: "Full" }],
  swim: [{ value: "1k", label: "1K" }, { value: "2k", label: "2K" },
    { value: "5k", label: "5K" }, { value: "10k-plus", label: "10K+" }],
  cycling: [{ value: "under-100k", label: "Under 100K" }, { value: "100k-plus", label: "100K+" },
    { value: "160k-plus", label: "160K+" }],
};
export function RacePicker({ variant, onSelect, onOpenTrip }: RacePickerProps) {
  const styles = useRacePickerStyles();
  const [query, setQuery] = useState("");
  const [debouncedQuery, setDebouncedQuery] = useState("");
  const [discipline, setDiscipline] = useState<RaceDiscipline | null>(null);
  const [distance, setDistance] = useState<RaceDistanceClass | null>(null);
  const [location, setLocation] = useState("");
  const [initial, setInitial] = useState<RaceEvent[] | null>(null);
  const initialRequestRef = useRef<Promise<RaceEvent[]> | null>(null);
  const [results, setResults] = useState<RaceEvent[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(false);
  const [selectionError, setSelectionError] = useState(false);
  const [busyRow, setBusyRow] = useState<string | null>(null);
  const busyRef = useRef(false);
  const [retry, setRetry] = useState(0);
  const [trips, setTrips] = useState<Trip[] | null>(null);
  const [tripsError, setTripsError] = useState(false);
  const trimmedQuery = query.trim();
  const resultsMode = Boolean(trimmedQuery || discipline || location);
  const waitingForDebounce = trimmedQuery !== debouncedQuery;

  useEffect(() => {
    const controller = new AbortController();
    setTrips(null); setTripsError(false);
    getTrips(controller.signal).then((value) => {
      if (!controller.signal.aborted) setTrips(value);
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) { console.error("Could not load trips", failure); setTripsError(true); }
    });
    return () => controller.abort();
  }, [retry]);

  useEffect(() => {
    if (!trimmedQuery) {
      setDebouncedQuery("");
      return;
    }
    const timer = window.setTimeout(() => setDebouncedQuery(trimmedQuery), 250);
    return () => window.clearTimeout(timer);
  }, [trimmedQuery]);

  useEffect(() => {
    if (waitingForDebounce) return;
    const controller = new AbortController();
    let active = true;
    const isInitial = !initial;
    if (!isInitial && !debouncedQuery && !discipline) {
      setLoading(false);
      setError(false);
      return () => { active = false; };
    }
    setLoading(true);
    setError(false);
    if (isInitial && !initialRequestRef.current) {
      initialRequestRef.current = getRaces(null, "", controller.signal).catch((failure: unknown) => {
        initialRequestRef.current = null;
        throw failure;
      });
    }
    const request = isInitial ? initialRequestRef.current! : getRaces(discipline, debouncedQuery, controller.signal);
    request.then((races) => {
      if (!active) return;
      if (isInitial) {
        setInitial(races);
      } else {
        setResults(races);
      }
      setLoading(false);
    }).catch((requestError: unknown) => {
      if (!active) return;
      console.error("Could not load race catalog", requestError);
      setError(true);
      setLoading(false);
    });
    return () => {
      active = false;
      if (!isInitial) controller.abort();
    };
  }, [debouncedQuery, discipline, initial, retry, waitingForDebounce]);

  const selectRace = async (race: RaceEvent, rowKey: string, existingTrip: Trip | undefined) => {
    if (busyRef.current) return;
    busyRef.current = true;
    setBusyRow(rowKey);
    setSelectionError(false);
    const intent = race.entryType === "open" ? "plan" : "track";
    try {
      if (existingTrip) await onOpenTrip(existingTrip.id);
      else await onSelect(race.id, intent);
    } catch (selectionFailure: unknown) {
      console.error("Could not select race", selectionFailure);
      setSelectionError(true);
    } finally {
      busyRef.current = false;
      setBusyRow(null);
    }
  };

  const renderRow = (race: RaceEvent, section: string) => {
    const rowKey = `${section}:${race.id}`;
    const busy = busyRow === rowKey;
    const isOpen = race.entryType === "open";
    const today = new Date().toISOString().slice(0, 10);
    const existingTrip = isOpen ? trips?.find((trip) => trip.raceId === race.id &&
      (trip.status === "planning" || trip.status === "ballot-pending") &&
      trip.raceStartDate === race.nextDate &&
      ((trip.raceStartDate ?? trip.arriveDate) === null || (trip.raceStartDate ?? trip.arriveDate)! >= today) &&
      (race.nextDate === null || race.nextDate >= today)) : undefined;
    return (
      <button key={race.id} type="button" className={styles.row} disabled={busyRow !== null}
        onClick={() => { void selectRace(race, rowKey, existingTrip); }}>
        <span className={styles.rowContent}>
          {race.series !== null && <span className={styles.series}>{race.series}</span>}
          <span className={styles.raceName}>{race.name}</span>
          <span className={styles.meta}>{race.city}, {race.country} · {race.distanceLabel}</span>
          <RaceDateLine startDate={race.nextDate} endDate={race.nextEndDate} typicalMonth={race.typicalMonth} entryType={race.entryType} />
        </span>
        <span className={mergeClasses(styles.cta, isOpen ? styles.ctaPrimary : styles.ctaSecondary)}>
          {busy && <LoaderCircle size={16} className={styles.spinner} aria-hidden="true" />}
          {existingTrip ? "Open trip" : isOpen ? "Plan this race" : "Track it"}
        </span>
      </button>
    );
  };

  const countries = [...new Set((initial ?? []).map((race) => race.country))].sort((a, b) => a.localeCompare(b));
  const matching = debouncedQuery || discipline ? results : initial ?? [];
  const visible = matching.filter((race) => (!location || race.country === location) &&
    (!distance || race.distanceClasses.includes(distance)))
    .slice().sort((a, b) => a.name.localeCompare(b.name));
  const distanceOptions = discipline && discipline !== "hyrox" ? distances[discipline] : [];
  const distanceLabel = distanceOptions.find((option) => option.value === distance)?.label;
  const popular = (initial ?? []).filter((race) => race.featuredRank !== null)
    .sort((a, b) => a.featuredRank! - b.featuredRank!);
  const all = [...(initial ?? [])].sort((a, b) => a.name.localeCompare(b.name));
  const isLoading = loading || waitingForDebounce || (!trips && !tripsError);

  return (
    <div className={mergeClasses(styles.root, variant === "onboarding" && styles.onboarding)}>
      <header className={styles.header}>
        <p className={styles.eyebrow}>{variant === "dashboard" ? "PLAN A RACE" : "STEP 02 — YOUR FIRST RACE"}</p>
        {variant === "dashboard" ? <h1>Find your <em>race</em>.</h1> : <h2 id="onboarding-title">Add your first <em>race</em>.</h2>}
        <p id={variant === "onboarding" ? "onboarding-description" : undefined}>
          {variant === "dashboard" ? "Search the catalog, pick a race, and build the weekend around it." : "Pick the race this trip is built around. You can add more later."}
        </p>
      </header>
      <div className={styles.controls}>
        <div className={mergeClasses(styles.search, variant === "onboarding" && styles.onboardingSearch)}>
          <Search size={19} aria-hidden="true" />
          <input aria-label="Search by race or city" placeholder="Search by race or city" value={query} onChange={(event) => setQuery(event.target.value)} />
          {query && <button type="button" aria-label="Clear search" onClick={() => setQuery("")}><X size={18} /></button>}
        </div>
        <div className={styles.filterRow}>
          <div className={styles.filters} role="radiogroup" aria-label="Filter by discipline">
            {filters.map((filter) => (
              <label key={filter.label} className={mergeClasses(styles.filter, discipline === filter.value && styles.filterSelected)}>
                <input type="radio" name={`race-discipline-${variant}`} checked={discipline === filter.value}
                  onChange={() => { setDiscipline(filter.value); setDistance(null); }} />
                {filter.label}
              </label>
            ))}
          </div>
          <SharedDropdown className={styles.location} labelledBy={`race-location-label-${variant}`} value={location} onChange={setLocation}
            disabled={!initial} options={[{ value: "", label: "All locations" }, ...countries.map((country) => ({ value: country, label: country }))]} />
          <span id={`race-location-label-${variant}`} className={styles.srOnly}>Location</span>
          {distanceOptions.length > 0 && <div className={mergeClasses(styles.filters, styles.distanceRow)} role="radiogroup" aria-label="Filter by distance">
            {[{ value: null, label: "Any distance" }, ...distanceOptions].map((option) => (
              <label key={option.label} className={mergeClasses(styles.filter, styles.distanceFilter, distance === option.value && styles.distanceSelected)}>
                <input type="radio" name={`race-distance-${variant}`} checked={distance === option.value}
                  onChange={() => setDistance(option.value)} />
                {option.label}
              </label>
            ))}
          </div>}
        </div>
        <div className={styles.countRow}>
          <p className={styles.count} aria-live="polite">
            {!isLoading && !error && `${visible.length} races${discipline ? ` · ${filters.find((filter) => filter.value === discipline)?.label}` : ""}${distanceLabel ? ` · ${distanceLabel}` : ""}${location ? ` · ${location}` : ""}${trimmedQuery ? ` · matching "${trimmedQuery}"` : ""}`}
          </p>
          {resultsMode && <button className={styles.clear} type="button" onClick={() => { setQuery(""); setDiscipline(null); setDistance(null); setLocation(""); }}>Clear search &amp; filters</button>}
        </div>
      </div>
      {selectionError && <p className={styles.selectionError} role="alert">We couldn't select that race. Please try again.</p>}
      <div className={mergeClasses(styles.list, variant === "onboarding" && styles.onboardingList)} aria-busy={isLoading}>
        {isLoading ? <div className={styles.rows}>{Array.from({ length: 6 }, (_, index) => <div key={index} className={styles.skeleton} aria-hidden="true"><Skeleton width="30%" height={10} radius={5} /><Skeleton width="65%" height={10} radius={5} /><Skeleton width="45%" height={10} radius={5} /></div>)}</div>
          : error || tripsError ? <div className={styles.state}><h3>We couldn't load races and trips.</h3><p>Check your connection and try again.</p><button className={styles.retry} type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button></div>
          : resultsMode && visible.length === 0 ? <div className={styles.state}><h3>No races match those filters.</h3><p>Try a different search or clear the filters to see the full catalog.</p></div>
          : resultsMode ? <section><h3 className={styles.sectionTitle}>RESULTS</h3><div className={styles.rows}>{visible.map((race) => renderRow(race, "results"))}</div></section>
          : <><section><h3 className={styles.sectionTitle}>POPULAR</h3><div className={mergeClasses(styles.rows, variant === "dashboard" && styles.popularGrid)}>{popular.map((race) => renderRow(race, "popular"))}</div></section>
            <section><h3 className={styles.sectionTitle}>ALL RACES</h3><div className={styles.rows}>{all.map((race) => renderRow(race, "all"))}</div></section></>}
      </div>
    </div>
  );
}
