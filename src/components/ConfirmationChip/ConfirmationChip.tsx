import { useEffect, useRef, useState } from "react";
import { makeStyles } from "@fluentui/react-components";

const useStyles = makeStyles({
  chip: {
    display: "inline-flex",
    alignItems: "center",
    justifySelf: "start",
    border: 0,
    borderRadius: "999px",
    padding: "5px 9px",
    backgroundColor: "#e7f2ec",
    color: "#1f5c46",
    fontFamily: "inherit",
    fontSize: "10px",
    fontWeight: 700,
    cursor: "pointer",
    "&:focus-visible": { outline: "2px solid #1f5c46", outlineOffset: "2px" },
  },
});

export function ConfirmationChip({ code }: { code: string }) {
  const styles = useStyles();
  const [copied, setCopied] = useState(false);
  const resetTimer = useRef<number | undefined>(undefined);

  useEffect(() => () => {
    if (resetTimer.current !== undefined) window.clearTimeout(resetTimer.current);
  }, []);

  const copyCode = async () => {
    try {
      await navigator.clipboard.writeText(code);
    } catch {
      setCopied(false);
      if (resetTimer.current !== undefined) {
        window.clearTimeout(resetTimer.current);
        resetTimer.current = undefined;
      }
      return;
    }

    setCopied(true);
    if (resetTimer.current !== undefined) window.clearTimeout(resetTimer.current);
    resetTimer.current = window.setTimeout(() => {
      setCopied(false);
      resetTimer.current = undefined;
    }, 1500);
  };

  return (
    <button className={styles.chip} type="button" onClick={() => { void copyCode(); }}>
      {copied ? "Copied" : `Conf. ${code}`}
    </button>
  );
}
