import { makeStyles } from "@fluentui/react-components";

export const dashboardHeroBackground = "#0f2338";

export const useDashboardStyles = makeStyles({
  page: { minHeight: "100vh", backgroundColor: "#f8f6f1", color: "#0f2338" },
  content: { maxWidth: "1000px", margin: "0 auto", padding: "40px 24px 80px" },
  eyebrow: { color: "#23664e", fontSize: "11px", fontWeight: 700, letterSpacing: ".18em", margin: "0 0 12px" },
  title: { fontSize: "clamp(30px, 5vw, 44px)", letterSpacing: "-.04em", margin: "0 0 12px", "& em": { color: "#23664e", fontFamily: "Georgia, serif", fontWeight: 400 } },
  subtitle: { color: "#69798a", lineHeight: 1.6, margin: "0 0 32px" },
  hero: { padding: "32px", borderRadius: "10px", backgroundColor: dashboardHeroBackground, color: "#fff", "& h2": { margin: "12px 0", fontSize: "clamp(26px, 4vw, 36px)" }, "& p": { margin: "6px 0", color: "#cbd5e1" }, "& p:first-child": { color: "#a7f3d0" }, "@media (max-width: 600px)": { padding: "24px" } },
  heroKicker: { fontSize: "11px", fontWeight: 700, letterSpacing: ".16em" },
  heroChips: { display: "flex", flexWrap: "wrap", alignItems: "flex-end", gap: "8px" },
  countdown: { display: "inline-block", borderRadius: "999px", padding: "6px 10px", backgroundColor: "#eaf2ed", color: "#23664e", fontSize: "11px", fontWeight: 700 },
  heroLink: { display: "inline-flex", alignItems: "center", gap: "8px", marginTop: "24px", padding: "12px 16px", borderRadius: "5px", backgroundColor: "#fff", color: "#132c46", fontWeight: 700, textDecoration: "none", "&:hover": { textDecoration: "underline" } },
  section: { marginTop: "32px", "& h2": { fontSize: "20px", margin: "0 0 14px" } },
  cards: { display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(min(100%, 240px), 1fr))", gap: "12px" },
  card: { display: "block", padding: "22px", backgroundColor: "#fff", border: "1px solid #e6e8e7", borderRadius: "10px", color: "#0f2338", textDecoration: "none", "&:hover": { border: "1px solid #91b5a3" }, "& h3": { margin: "0 0 8px", fontSize: "17px" }, "& p": { margin: "4px 0", color: "#69798a", fontSize: "13px" } },
  cardDate: { display: "flex", flexWrap: "wrap", alignItems: "center", justifyContent: "space-between", gap: "8px" },
  deadlines: { margin: 0, padding: 0, listStyleType: "none", border: "1px solid #e6e8e7", borderRadius: "10px", backgroundColor: "#fff", "& li + li": { borderTop: "1px solid #e6e8e7" }, "& a": { display: "flex", flexWrap: "wrap", alignItems: "center", gap: "12px", padding: "16px 20px", color: "#0f2338", textDecoration: "none" }, "& a:hover": { backgroundColor: "#f3f8f5" }, "& time": { color: "#516478", fontSize: "13px", minWidth: "100px" }, "& svg": { marginLeft: "auto" } },
  tracker: { display: "flex", flexWrap: "wrap", alignItems: "center", gap: "12px", padding: "20px", border: "1px solid #e6e8e7", borderRadius: "10px", backgroundColor: "#fff", color: "#0f2338", textDecoration: "none", "&:hover": { border: "1px solid #91b5a3" }, "& span": { color: "#516478", fontSize: "13px" }, "& svg": { marginLeft: "auto" } },
  retry: { border: 0, background: "none", padding: 0, color: "#365d70", cursor: "pointer", fontWeight: 600, textDecoration: "underline" },
});
