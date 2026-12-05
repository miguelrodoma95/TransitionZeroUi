import { makeStyles } from "@fluentui/react-components";

export const skeletonTint = "#e2e8f0";

export const useSkeletonStyles = makeStyles({
  block: {
    display: "block",
    height: "12px",
    borderRadius: "6px",
    backgroundColor: skeletonTint,
    animationName: { from: { opacity: 0.5 }, to: { opacity: 1 } },
    animationDuration: "1s",
    animationDirection: "alternate",
    animationIterationCount: "infinite",
    animationTimingFunction: "ease-in-out",
    "@media (prefers-reduced-motion: reduce)": { animationName: "none", opacity: 1 },
  },
  hidden: {
    position: "absolute",
    width: "1px",
    height: "1px",
    margin: "-1px",
    padding: 0,
    overflow: "hidden",
    clip: "rect(0 0 0 0)",
    whiteSpace: "nowrap",
    border: 0,
  },
  row: { display: "flex", alignItems: "center", gap: "8px", flexWrap: "wrap" },
});
