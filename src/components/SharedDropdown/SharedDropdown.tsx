import { useId, useState } from "react";
import { Dropdown, Option, makeStyles, mergeClasses } from "@fluentui/react-components";

type Choice<T extends string> = { value: T; label: string };

const useStyles = makeStyles({
  root: { width: "100%", minWidth: 0 },
  button: {
    minHeight: "46px", width: "100%", padding: "0 12px", border: "1px solid #ccd5d5",
    borderRadius: "5px", backgroundColor: "#fff", color: "#0f2338", fontSize: "13px",
    "&:focus-visible": { outline: "2px solid #23664e", outlineOffset: "2px" },
  },
  listbox: { backgroundColor: "#fff", border: "1px solid #ccd5d5", borderRadius: "5px", padding: "4px" },
  option: {
    minHeight: "40px", color: "#0f2338", fontSize: "13px",
    "&[aria-selected='true']": { backgroundColor: "#e9eef5", color: "#0f2338", fontWeight: 600 },
    "&:hover": { backgroundColor: "#e9eef5" },
    "& [aria-hidden='true']": { color: "#23664e" },
  },
  action: { borderTop: "1px solid #e6e8e7", color: "#23664e", fontWeight: 600 },
});

export function SharedDropdown<T extends string>({
  id, name, options, value, defaultValue, onChange, placeholder, disabled, required,
  describedBy, labelledBy, invalid, className, action,
}: {
  id?: string;
  name?: string;
  options: readonly Choice<T>[];
  value?: T;
  defaultValue?: T;
  onChange?: (value: T) => void;
  placeholder?: string;
  disabled?: boolean;
  required?: boolean;
  describedBy?: string;
  labelledBy?: string;
  invalid?: boolean;
  className?: string;
  action?: { label: string; onSelect: () => void };
}) {
  const styles = useStyles();
  const [uncontrolledValue, setUncontrolledValue] = useState(defaultValue);
  const selected = value === undefined ? uncontrolledValue : value;
  const selectedOption = options.find((option) => option.value === selected);
  let actionValue = useId();
  while (options.some((option) => option.value === actionValue)) actionValue += ":";

  return <>
    <Dropdown
      id={id}
      root={{ className: mergeClasses(styles.root, className) }}
      className={styles.button}
      listbox={{ className: styles.listbox }}
      inlinePopup
      disabled={disabled}
      aria-required={required || undefined}
      aria-invalid={invalid || undefined}
      aria-describedby={describedBy}
      aria-labelledby={labelledBy}
      placeholder={placeholder}
      value={selectedOption?.label ?? ""}
      selectedOptions={selectedOption ? [selectedOption.value] : []}
      onOptionSelect={(_, data) => {
        if (action && data.optionValue === actionValue) { action.onSelect(); return; }
        const choice = options.find((option) => option.value === data.optionValue);
        if (choice) { setUncontrolledValue(choice.value); onChange?.(choice.value); }
      }}
    >
      {options.map((option) => <Option key={option.value} value={option.value} className={styles.option}>{option.label}</Option>)}
      {action && <Option value={actionValue} className={mergeClasses(styles.option, styles.action)}>{action.label}</Option>}
    </Dropdown>
    {name && <input type="hidden" name={name} value={selected ?? ""} disabled={disabled} />}
  </>;
}
