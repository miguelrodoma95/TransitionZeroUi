import { request } from "./authService";

export interface TravelSegment {
  id: string; tripId: string; type: "flight" | "train" | "drive" | "ferry";
  carrier: string | null; number: string | null; fromLocation: string; toLocation: string;
  departAt: string; arriveAt: string; confirmationCode: string | null;
}
export interface Lodging {
  id: string; tripId: string; name: string; address: string | null;
  checkIn: string; checkOut: string; freeCancellationUntil: string | null; confirmationCode: string | null;
  latitude: number | null; longitude: number | null; geocodeStatus: "resolved" | "unresolved" | null;
}
export interface CrewMember { id: string; tripId: string; name: string }
export type TravelInput = Omit<TravelSegment, "id" | "tripId">;
export type LodgingInput = Omit<Lodging, "id" | "tripId" | "latitude" | "longitude" | "geocodeStatus"> & {
  latitude?: number; longitude?: number;
};

const path = (tripId: string, collection: string, id?: string) =>
  `/api/trips/${encodeURIComponent(tripId)}/${collection}${id ? `/${encodeURIComponent(id)}` : ""}`;

export function getTravel(tripId: string, signal?: AbortSignal): Promise<TravelSegment[]> {
  return request(path(tripId, "travel"), { signal }, true);
}
export function getLodging(tripId: string, signal?: AbortSignal): Promise<Lodging[]> {
  return request(path(tripId, "lodging"), { signal }, true);
}
export function getCrew(tripId: string, signal?: AbortSignal): Promise<CrewMember[]> {
  return request(path(tripId, "crew"), { signal }, true);
}
export function saveItem<T>(tripId: string, collection: "travel" | "lodging" | "crew", input: object, id?: string): Promise<T> {
  return request(path(tripId, collection, id), { method: id ? "PATCH" : "POST", body: JSON.stringify(input) }, true);
}
export function deleteItem(tripId: string, collection: "travel" | "lodging" | "crew", id: string): Promise<void> {
  return request(path(tripId, collection, id), { method: "DELETE" }, true);
}
