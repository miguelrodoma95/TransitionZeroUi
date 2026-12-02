import { request } from "./authService";

export type UserTag = "travel" | "lodging" | "packet-pickup" | "gear-check" | "dining" | "tourism" | "spectator-spot";
export interface ItineraryInput {
  title: string; date: string; startTime: string | null; endTime: string | null;
  tag: UserTag | null; location: string | null; details: string | null;
  latitude?: number; longitude?: number;
}
export interface TimelineItem extends Omit<ItineraryInput, "tag"> {
  kind: "custom" | "segment" | "lodging-checkin" | "lodging-checkout" | "race";
  sourceId: string | null; endDate: string | null; tag: UserTag | "race" | null;
  confirmationCode: string | null;
  geocodeStatus: "resolved" | "unresolved" | null;
}
export interface Timeline { days: { date: string; items: TimelineItem[] }[] }

const root = (tripId: string) => `/api/trips/${encodeURIComponent(tripId)}`;

export function getTimeline(tripId: string, signal?: AbortSignal): Promise<Timeline> {
  return request(`${root(tripId)}/timeline`, { signal }, true);
}
export function saveItineraryItem(tripId: string, input: ItineraryInput, id?: string): Promise<unknown> {
  return request(`${root(tripId)}/itinerary-items${id ? `/${encodeURIComponent(id)}` : ""}`,
    { method: id ? "PATCH" : "POST", body: JSON.stringify(input) }, true);
}
export function deleteItineraryItem(tripId: string, id: string): Promise<void> {
  return request(`${root(tripId)}/itinerary-items/${encodeURIComponent(id)}`, { method: "DELETE" }, true);
}
