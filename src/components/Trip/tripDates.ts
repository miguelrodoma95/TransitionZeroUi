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
