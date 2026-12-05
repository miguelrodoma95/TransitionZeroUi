import { dateAnchor } from "../components/DateInput/dateAnchor";
import { localToday } from "../components/Trip/tripDates";
import type { TrackerEntry, TrackerStatus } from "./trackerService";

export const TRACKER_GROUPS: TrackerStatus[] = ["watching", "entered", "got-in", "didnt-get-in"];

function sortKey(entry: TrackerEntry, today: string): [number, string] {
  if (entry.status === "watching") {
    if (entry.entryOpensAt) return [0, entry.entryOpensAt.slice(0, 10)];
    if (entry.raceStartDate) return [1, entry.raceStartDate];
    return [2, dateAnchor(null, null, null, entry.typicalMonth, false, today)];
  }
  if (entry.status === "entered") {
    if (entry.resultsDate) return [0, entry.resultsDate];
    return entry.raceStartDate ? [1, entry.raceStartDate] : [2, ""];
  }
  return entry.raceStartDate ? [0, entry.raceStartDate] : [1, ""];
}

export function orderTrackerEntries(entries: TrackerEntry[], today = localToday()): TrackerEntry[] {
  return entries.slice().sort((a, b) => {
    const group = TRACKER_GROUPS.indexOf(a.status) - TRACKER_GROUPS.indexOf(b.status);
    if (group) return group;
    const [aRank, aDate] = sortKey(a, today);
    const [bRank, bDate] = sortKey(b, today);
    const rank = aRank - bRank;
    if (rank) return rank;
    const date = aDate.localeCompare(bDate);
    if (date) return a.status === "didnt-get-in" ? -date : date;
    return a.raceName.localeCompare(b.raceName);
  });
}

type TrackerEvent = { entry: TrackerEntry; date: string; label: "Ballot opens" | "Result expected" };

export function nextTrackerEvent(entries: TrackerEntry[], today = localToday()): TrackerEvent | null {
  const events = entries.flatMap<TrackerEvent>((entry) => {
    if (entry.status === "watching" && entry.entryOpensAt)
      return [{ entry, date: entry.entryOpensAt.slice(0, 10), label: "Ballot opens" as const }];
    if (entry.status === "entered" && entry.resultsDate)
      return [{ entry, date: entry.resultsDate, label: "Result expected" as const }];
    return [];
  }).filter((event) => event.date >= today);
  events.sort((a, b) => a.date.localeCompare(b.date) || a.entry.raceName.localeCompare(b.entry.raceName));
  return events[0] ?? null;
}
