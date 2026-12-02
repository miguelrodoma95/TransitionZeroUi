import { request } from "./authService";
import type { TrackerStatus } from "./trackerService";
import type { Trip } from "./tripsService";

export interface DashboardData {
  nextTrip: Trip | null;
  upcomingTrips: Trip[];
  comingUp: { date: string; kind: "race-day" | "cancellation"; label: string; tripId: string }[];
  tracker: { count: number; nextEntryName: string; nextEntryStatus: TrackerStatus } | null;
}

export function getDashboard(signal?: AbortSignal): Promise<DashboardData> {
  return request<DashboardData>("/api/dashboard", { signal }, true);
}
