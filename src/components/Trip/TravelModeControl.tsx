import { useId } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { useTripStyles } from "./Trip.styles";

export function TravelModeControl({ isLocal, onChange, disabled = false }: {
  isLocal: boolean; onChange: (isLocal: boolean) => void; disabled?: boolean;
}) {
  const styles = useTripStyles();
  const name = useId();
  return <fieldset className={styles.modeControl} disabled={disabled}>
    <legend className={styles.modeLegend}>Getting there</legend>
    {[{ local: false, label: "Traveling there" }, { local: true, label: "It's local" }].map(({ local, label }) =>
      <label key={label} className={mergeClasses(styles.modeOption, isLocal === local && styles.modeSelected)}>
        <input type="radio" name={name} checked={isLocal === local} onChange={() => onChange(local)} />{label}
      </label>)}
  </fieldset>;
}
