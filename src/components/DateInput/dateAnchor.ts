import { localToday } from "../Trip/tripDates";

export function dateAnchor(
  value: string | null | undefined,
  arriveDate: string | null | undefined,
  raceStartDate: string | null | undefined,
  typicalMonth: number | null | undefined,
  past = false,
  today = localToday(),
): string {
  if (value && validDate(value.slice(0, 10))) return value.slice(0, 10);
  if (arriveDate && validDate(arriveDate)) return arriveDate;
  if (raceStartDate && validDate(raceStartDate)) return raceStartDate;
  if (typicalMonth && typicalMonth >= 1 && typicalMonth <= 12) {
    const month = String(typicalMonth).padStart(2, "0");
    let year = Number(today.slice(0, 4));
    const candidate = `${year}-${month}-01`;
    if (past ? candidate > today : candidate < today) year += past ? -1 : 1;
    return `${year}-${month}-01`;
  }
  return today;
}

export function validDate(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const [year, month, day] = value.split("-").map(Number);
  const date = new Date(0);
  date.setUTCFullYear(year, month - 1, day);
  return year > 0 && date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day;
}
