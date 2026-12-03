export const raceMonths = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
const shortMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

export function formatRaceDate(date: string, end: string | null): string {
  const [year, month, day] = date.split("-").map(Number);
  if (!end) return `${day} ${shortMonths[month - 1]} ${year}`;
  const [endYear, endMonth, endDay] = end.split("-").map(Number);
  if (year === endYear && month === endMonth)
    return `${day}–${endDay} ${shortMonths[month - 1]} ${year}`;
  if (year === endYear)
    return `${day} ${shortMonths[month - 1]} – ${endDay} ${shortMonths[endMonth - 1]} ${year}`;
  return `${day} ${shortMonths[month - 1]} ${year} – ${endDay} ${shortMonths[endMonth - 1]} ${endYear}`;
}

export function formatEntryWindow(start: string, end: string, repeatMonth = false): string {
  const [year, month, day] = start.slice(0, 10).split("-").map(Number);
  const [endYear, endMonth, endDay] = end.slice(0, 10).split("-").map(Number);
  if (year === endYear && month === endMonth && !repeatMonth)
    return `${shortMonths[month - 1]} ${day}–${endDay}, ${year}`;
  if (year === endYear)
    return `${shortMonths[month - 1]} ${day} – ${shortMonths[endMonth - 1]} ${endDay}, ${year}`;
  return `${shortMonths[month - 1]} ${day}, ${year} – ${shortMonths[endMonth - 1]} ${endDay}, ${endYear}`;
}

export function formatResultsDate(date: string): string {
  const [, month, day] = date.split("-").map(Number);
  return `${shortMonths[month - 1]} ${day}`;
}

export function shiftDate(date: string, days: number): string {
  if (!date) return "";
  const value = new Date(`${date}T00:00:00Z`);
  if (Number.isNaN(value.getTime())) return "";
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
}

export function formatTripWindow(start: string, end: string): string {
  const [startYear, startMonth, startDay] = start.split("-").map(Number);
  const [endYear, endMonth, endDay] = end.split("-").map(Number);
  const weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
  const weekday = (date: string) => weekdays[new Date(`${date}T00:00:00Z`).getUTCDay()];
  const startMonthText = startMonth !== endMonth || startYear !== endYear ? ` ${shortMonths[startMonth - 1]}` : "";
  const startYearText = startYear !== endYear ? ` ${startYear}` : "";
  return `${weekday(start)} ${startDay}${startMonthText}${startYearText} → ${weekday(end)} ${endDay} ${shortMonths[endMonth - 1]} ${endYear}`;
}
