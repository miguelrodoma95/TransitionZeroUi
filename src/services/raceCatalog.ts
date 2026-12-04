import { request } from "./authService";
import type { Discipline } from "../types";

export type RaceDiscipline = Discipline;
export type RaceEntryType = "open" | "ballot" | "qualifying-time" | "qualification-only";
export type RaceDistanceClass = "5k" | "10k" | "half" | "marathon" | "ultra" |
  "sprint" | "olympic" | "70.3" | "full" | "1k" | "2k" | "10k-plus" |
  "under-100k" | "100k-plus" | "160k-plus";

export interface RaceEvent {
  id: string;
  name: string;
  discipline: RaceDiscipline;
  series: string | null;
  city: string;
  country: string;
  distanceLabel: string;
  distanceClasses: RaceDistanceClass[];
  entryType: RaceEntryType;
  nextDate: string | null;
  nextEndDate: string | null;
  typicalMonth: number;
  entryOpensAt: string | null;
  entryClosesAt: string | null;
  resultsDate: string | null;
  officialUrl: string | null;
  featuredRank: number | null;
}

export async function getRaces(discipline: RaceDiscipline | null, query: string, signal: AbortSignal): Promise<RaceEvent[]> {
  const params = new URLSearchParams();
  if (discipline) params.set("discipline", discipline);
  if (query) params.set("q", query);
  const suffix = params.toString();
  const races = await request<RaceEvent[]>(`/api/races${suffix ? `?${suffix}` : ""}`, { signal }, true);
  if (!Array.isArray(races)) throw new Error("The race catalog response was not a list.");
  return races;
}

export function getRace(id: string, signal?: AbortSignal): Promise<RaceEvent> {
  return request<RaceEvent>(`/api/races/${encodeURIComponent(id)}`, { signal }, true);
}
