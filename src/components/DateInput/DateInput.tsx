import { useEffect, useId, useRef, useState } from "react";
import { makeStyles } from "@fluentui/react-components";
import { CalendarDays, ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight } from "lucide-react";
import { dateAnchor, validDate } from "./dateAnchor";

const useStyles = makeStyles({
  root: { position: "relative", minWidth: 0 },
  row: { display: "flex", flexWrap: "wrap", gap: "6px", alignItems: "stretch" },
  date: { minWidth: 0, flex: 1 },
  time: { minWidth: 0, flexBasis: "100%" },
  trigger: { border: "1px solid #ccd5d5", borderRadius: "5px", backgroundColor: "#fff", color: "#0f2338", cursor: "pointer", padding: "0 10px", "&:disabled": { cursor: "default", opacity: .6 } },
  popup: { position: "absolute", top: "100%", left: 0, zIndex: 10, width: "280px", maxWidth: "90vw", backgroundColor: "#fff", color: "#0f2338", border: "1px solid #ccd5d5", borderRadius: "5px", padding: "10px", boxShadow: "0 6px 16px rgba(15,35,56,.14)" },
  heading: { display: "flex", alignItems: "center", justifyContent: "space-between", gap: "4px" },
  nav: { border: 0, backgroundColor: "transparent", color: "#365d70", cursor: "pointer", padding: "4px", display: "inline-flex" },
  grid: { display: "grid", gridTemplateColumns: "repeat(7, 1fr)", gap: "2px", textAlign: "center", fontSize: "12px", marginTop: "8px" },
  weekday: { padding: "4px 0", color: "#667988", fontWeight: 700 },
  day: { border: 0, borderRadius: "4px", minHeight: "32px", backgroundColor: "#fff", color: "#0f2338", cursor: "pointer", "&:hover, &:focus-visible": { backgroundColor: "#eaf2ed" }, "&:disabled": { color: "#aab4bc", cursor: "default" }, "&[aria-pressed='true']": { backgroundColor: "#23664e", color: "#fff" } },
});

type Props = {
  id: string;
  name?: string;
  value?: string;
  defaultValue?: string | null;
  onChange?: (value: string) => void;
  required?: boolean;
  disabled?: boolean;
  min?: string;
  max?: string;
  dateTime?: boolean;
  anchor: string;
  describedBy?: string;
  invalid?: boolean;
  timeLabel?: string;
};

export function DateInput({ id, name, value, defaultValue, onChange, required, disabled, min, max, dateTime, anchor, describedBy, invalid, timeLabel }: Props) {
  const styles = useStyles();
  const popupId = useId();
  const [internal, setInternal] = useState(defaultValue ?? "");
  const selected = value ?? internal;
  const [date, setDate] = useState(selected.slice(0, 10));
  const [time, setTime] = useState(selected.slice(11));
  const [open, setOpen] = useState(false);
  const [month, setMonth] = useState("");
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const dateValue = dateTime ? date : selected;

  useEffect(() => {
    const message = dateValue && !validDate(dateValue) ? "Enter a valid date in YYYY-MM-DD format."
      : dateValue && min && validDate(min) && dateValue < min ? `Date must be on or after ${min}.`
      : dateValue && max && validDate(max) && dateValue > max ? `Date must be on or before ${max}.` : "";
    input.current?.setCustomValidity(message);
  }, [dateValue, min, max]);

  useEffect(() => {
    if (!open) return;
    const close = (event: PointerEvent) => { if (!root.current?.contains(event.target as Node)) setOpen(false); };
    document.addEventListener("pointerdown", close);
    return () => document.removeEventListener("pointerdown", close);
  }, [open]);

  const change = (next: string) => { setInternal(next); onChange?.(next); };
  const changeDate = (next: string) => {
    if (dateTime) { setDate(next); change(next && time ? `${next}T${time}` : ""); }
    else change(next);
  };
  const changeTime = (next: string) => { setTime(next); change(date && next ? `${date}T${next}` : ""); };
  const openCalendar = () => {
    if (open) { setOpen(false); return; }
    setMonth(dateAnchor(validDate(dateValue) ? dateValue : null, anchor, null, null).slice(0, 7));
    setOpen(true);
  };
  const shiftMonth = (amount: number) => {
    const [year, monthNumber] = month.split("-").map(Number);
    const next = new Date(Date.UTC(year, monthNumber - 1 + amount, 1));
    setMonth(`${next.getUTCFullYear()}-${String(next.getUTCMonth() + 1).padStart(2, "0")}`);
  };
  const [year, monthNumber] = month.split("-").map(Number);
  const firstDay = month ? new Date(Date.UTC(year, monthNumber - 1, 1)).getUTCDay() : 0;
  const days = month ? new Date(Date.UTC(year, monthNumber, 0)).getUTCDate() : 0;
  const monthLabel = month ? new Intl.DateTimeFormat("en", { month: "long", year: "numeric", timeZone: "UTC" }).format(new Date(Date.UTC(year, monthNumber - 1, 1))) : "";

  return <div ref={root} className={styles.root} onKeyDown={(event) => {
    if (event.key === "Escape" && open) { event.preventDefault(); setOpen(false); trigger.current?.focus(); }
  }}>
    <div className={styles.row}>
      <input ref={input} className={styles.date} id={id} name={dateTime ? undefined : name} type="text" inputMode="numeric"
        placeholder="YYYY-MM-DD" value={dateValue} required={required} disabled={disabled}
        aria-describedby={describedBy} aria-invalid={invalid || undefined} onChange={(event) => changeDate(event.target.value)} />
      <button ref={trigger} className={styles.trigger} type="button" disabled={disabled} aria-label="Open calendar"
        aria-expanded={open} aria-controls={popupId} onClick={openCalendar}><CalendarDays size={18} /></button>
      {dateTime && <input className={styles.time} type="time" step={1} aria-label={timeLabel ?? "Time"} required={required} disabled={disabled} value={time} onChange={(event) => changeTime(event.target.value)} />}
      {dateTime && name && <input type="hidden" name={name} value={selected} disabled={disabled} />}
    </div>
    {open && <div id={popupId} className={styles.popup} role="group" aria-label="Calendar">
      <div className={styles.heading}>
        <button type="button" className={styles.nav} aria-label="Previous year" onClick={() => shiftMonth(-12)}><ChevronsLeft size={16} /></button>
        <button type="button" className={styles.nav} aria-label="Previous month" onClick={() => shiftMonth(-1)}><ChevronLeft size={16} /></button>
        <strong aria-live="polite">{monthLabel}</strong>
        <button type="button" className={styles.nav} aria-label="Next month" onClick={() => shiftMonth(1)}><ChevronRight size={16} /></button>
        <button type="button" className={styles.nav} aria-label="Next year" onClick={() => shiftMonth(12)}><ChevronsRight size={16} /></button>
      </div>
      <div className={styles.grid}>
        {["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"].map((day) => <span className={styles.weekday} key={day}>{day}</span>)}
        {Array.from({ length: firstDay }, (_, index) => <span key={`empty-${index}`} />)}
        {Array.from({ length: days }, (_, index) => {
          const day = index + 1;
          const candidate = `${month}-${String(day).padStart(2, "0")}`;
          return <button key={candidate} className={styles.day} type="button" aria-label={`${monthLabel} ${day}`} aria-pressed={candidate === dateValue}
            disabled={Boolean((min && validDate(min) && candidate < min) || (max && validDate(max) && candidate > max))}
            onClick={() => { changeDate(candidate); setOpen(false); trigger.current?.focus(); }}>{day}</button>;
        })}
      </div>
    </div>}
  </div>;
}
