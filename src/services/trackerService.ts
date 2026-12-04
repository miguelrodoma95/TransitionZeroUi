import { request } from "./authService";
import type { RaceDiscipline, RaceEntryType } from "./raceCatalog";

export type TrackerStatus = "watching" | "entered" | "got-in" | "didnt-get-in";

export const TRACKER_STATUS_LABELS: Record<TrackerStatus, string> = {
  watching: "Watching",
  entered: "Entered",
  "got-in": "Got in",
  "didnt-get-in": "Didn't get in",
};

export interface TrackerEntry {
  id: string;
  raceId: string;
  status: TrackerStatus;
  raceName: string;
  discipline: RaceDiscipline;
  city: string;
  country: string;
  entryType: RaceEntryType;
  raceStartDate: string | null;
  raceEndDate: string | null;
  typicalMonth: number;
  entryOpensAt: string | null;
  entryClosesAt: string | null;
  resultsDate: string | null;
  officialUrl: string | null;
  linkedTripId: string | null;
  linkedTripStatus: "planning" | "ballot-pending" | null;
  creationOrder: number;
}

export function getTrackerEntries(signal?: AbortSignal): Promise<TrackerEntry[]> {
  return request<TrackerEntry[]>("/api/tracker-entries", { signal }, true);
}

export function createTrackerEntry(raceId: string): Promise<TrackerEntry> {
  return request<TrackerEntry>("/api/tracker-entries", { method: "POST", body: JSON.stringify({ raceId }) }, true);
}

export function updateTrackerEntry(id: string, status: TrackerStatus): Promise<TrackerEntry> {
  return request<TrackerEntry>(`/api/tracker-entries/${encodeURIComponent(id)}`, {
    method: "PATCH", body: JSON.stringify({ status }),
  }, true);
}

export function deleteTrackerEntry(id: string): Promise<void> {
  return request<void>(`/api/tracker-entries/${encodeURIComponent(id)}`, { method: "DELETE" }, true);
}
