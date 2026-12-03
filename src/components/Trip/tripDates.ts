import { raceMonths } from "../../services/raceDates";
import type { Trip } from "../../services/tripsService";

export function localToday(): string {
  const now = new Date();
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
}

export function daysUntil(date: string, today: string): number {
  return (Date.parse(`${date}T00:00:00Z`) - Date.parse(`${today}T00:00:00Z`)) / 86400000;
}

export function formatCountdown(days: number): string {
  return days === 0 ? "Today" : days === 1 ? "Tomorrow" : `in ${days} days`;
}

export function unannouncedTripDate(trip: Trip): string {
  const month = trip.typicalMonth === null ? undefined : raceMonths[trip.typicalMonth - 1];
  return trip.arriveDate === null && trip.departDate === null && month ? `Usually in ${month}` : "Date to be confirmed";
}
