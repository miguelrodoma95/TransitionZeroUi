import { mergeClasses } from "@fluentui/react-components";
import type { RaceEntryType } from "../../services/raceCatalog";
import { formatRaceDate, raceMonths } from "../../services/raceDates";
import { useRacePickerStyles } from "./RacePicker.styles";

const entryLabels: Record<RaceEntryType, string> = {
  open: "Entries open", ballot: "Ballot entry",
  "qualifying-time": "Qualifying time", "qualification-only": "Qualification only",
};

export function RaceDateLine({ startDate, endDate, typicalMonth, entryType }: {
  startDate: string | null; endDate: string | null; typicalMonth: number; entryType: RaceEntryType;
}) {
  const styles = useRacePickerStyles();
  return <span className={styles.dateLine}>
    {startDate
      ? <span className={styles.date}>{formatRaceDate(startDate, endDate)}</span>
      : <span className={styles.usual}>Usually in {raceMonths[typicalMonth - 1]}</span>}
    <span className={mergeClasses(styles.entry, entryType === "open" ? styles.entryOpen : styles.entrySlate)}>{entryLabels[entryType]}</span>
  </span>;
}
