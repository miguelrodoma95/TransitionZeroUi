import { request } from "./authService";

export type TripResult = "finished" | "dnf" | "dns";

export interface Trip {
  id: string;
  raceId: string | null;
  trackerEntryId: string | null;
  status: "planning" | "ballot-pending";
  name: string;
  raceName: string;
  city: string;
  country: string | null;
  raceStartDate: string | null;
  raceEndDate: string | null;
  arriveDate: string | null;
  departDate: string | null;
  isLocal: boolean;
  typicalMonth: number | null;
  officialUrl: string | null;
  result: TripResult | null;
  finishTime: string | null;
  resultPromptDismissedAt: string | null;
}

type TripSource = { raceId: string } | { trackerEntryId: string } | {
  manualRace: { name: string; city: string; raceDate: string };
};
export type CreateTripRequest = TripSource & { name?: string; arriveDate?: string; departDate?: string; isLocal?: boolean };
export type UpdateTripRequest = { name?: string; arriveDate?: string; departDate?: string; isLocal?: false };

export function createTrip(input: CreateTripRequest): Promise<Trip> {
  return request<Trip>("/api/trips", { method: "POST", body: JSON.stringify(input) }, true);
}

export function getTrip(id: string, signal?: AbortSignal): Promise<Trip> {
  return request<Trip>(`/api/trips/${encodeURIComponent(id)}`, { signal }, true);
}

export function getTrips(signal?: AbortSignal): Promise<Trip[]> {
  return request<Trip[]>("/api/trips", { signal }, true);
}

export function updateTrip(id: string, input: UpdateTripRequest): Promise<Trip> {
  return request<Trip>(`/api/trips/${encodeURIComponent(id)}`, { method: "PATCH", body: JSON.stringify(input) }, true);
}

export function deleteTrip(id: string): Promise<void> {
  return request<void>(`/api/trips/${encodeURIComponent(id)}`, { method: "DELETE" }, true);
}

export function recordResult(id: string, result: TripResult | null, finishTime: string | null): Promise<Trip> {
  return request<Trip>(`/api/trips/${encodeURIComponent(id)}/result`, {
    method: "PATCH", body: JSON.stringify({ result, finishTime }),
  }, true);
}

export function dismissResultPrompt(id: string): Promise<void> {
  return request<void>(`/api/trips/${encodeURIComponent(id)}/result-prompt/dismiss`, { method: "POST" }, true);
}
