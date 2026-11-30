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

export function shiftDate(date: string, days: number): string {
  if (!date) return "";
  const value = new Date(`${date}T00:00:00Z`);
  if (Number.isNaN(value.getTime())) return "";
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
}
