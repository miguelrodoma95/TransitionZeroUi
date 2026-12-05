import type { CSSProperties, ReactNode } from "react";
import { mergeClasses } from "@fluentui/react-components";
import { useSkeletonStyles } from "./Skeleton.styles";

export function Skeleton({ width = "100%", height, radius, className, style }: {
  width?: CSSProperties["width"];
  height?: CSSProperties["height"];
  radius?: CSSProperties["borderRadius"];
  className?: string;
  style?: CSSProperties;
}) {
  const styles = useSkeletonStyles();
  return <span aria-hidden="true" className={mergeClasses(styles.block, className)}
    style={{ width, height, borderRadius: radius, ...style }} />;
}

export function SkeletonChips({ widths, height = 38 }: { widths: number[]; height?: number }) {
  const styles = useSkeletonStyles();
  return <div className={styles.row}>{widths.map((width, index) => <Skeleton key={index} width={width} height={height} radius={5} />)}</div>;
}

export function SkeletonRegion({ label, children, className }: { label: string; children: ReactNode; className?: string }) {
  const styles = useSkeletonStyles();
  return <div role="status" aria-busy="true" className={className}>
    <span className={styles.hidden}>{label}</span>
    {children}
  </div>;
}
