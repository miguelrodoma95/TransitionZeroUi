import { request } from "./authService";

export interface GearItem {
  id: string;
  name: string;
  category: string;
  isChecked: boolean;
  creationOrder: number;
}

export type GearInput = { name: string; category: string };
const path = (tripId: string) => `/api/trips/${encodeURIComponent(tripId)}/gear-items`;

export function getGear(tripId: string, signal?: AbortSignal): Promise<GearItem[]> {
  return request<GearItem[]>(path(tripId), { signal }, true);
}

export function createGear(tripId: string, input: GearInput): Promise<GearItem> {
  return request<GearItem>(path(tripId), { method: "POST", body: JSON.stringify(input) }, true);
}

export function updateGear(tripId: string, id: string, input: Partial<GearInput & { isChecked: boolean }>): Promise<GearItem> {
  return request<GearItem>(`${path(tripId)}/${encodeURIComponent(id)}`, { method: "PATCH", body: JSON.stringify(input) }, true);
}

export function deleteGear(tripId: string, id: string): Promise<void> {
  return request<void>(`${path(tripId)}/${encodeURIComponent(id)}`, { method: "DELETE" }, true);
}

export function seedGear(tripId: string): Promise<GearItem[]> {
  return request<GearItem[]>(`${path(tripId)}/seed-template`, { method: "POST" }, true);
}
