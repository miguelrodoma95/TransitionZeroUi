import { makeStyles } from "@fluentui/react-components";

export const useAppShellStyles = makeStyles({
  shell: { minHeight: "100vh", backgroundColor: "#f8f6f1" },
  header: {
    display: "flex", alignItems: "center", gap: "clamp(24px, 4vw, 56px)",
    minHeight: "64px", padding: "0 clamp(20px, 3vw, 40px)", backgroundColor: "#0f2338",
    "@media (max-width: 760px)": { minHeight: "60px", gap: "12px", padding: "0 16px" },
  },
  desktopNav: {
    display: "flex", alignSelf: "stretch", alignItems: "stretch", gap: "8px",
    "@media (max-width: 760px)": { display: "none" },
  },
  navLink: {
    display: "flex", alignItems: "center", padding: "0 14px", color: "#b9c9d7",
    textDecorationLine: "none", fontSize: "13px", fontWeight: 600,
    borderBottom: "3px solid transparent", borderTop: "3px solid transparent",
    "&:hover": { color: "#fff" },
  },
  active: { color: "#fff", borderBottomColor: "#a7d7be" },
  account: { display: "flex", alignItems: "center", gap: "14px", marginLeft: "auto", minWidth: 0, color: "#f8f6f1", "@media (max-width: 760px)": { gap: "8px" } },
  name: { flex: "0 1 auto", minWidth: 0, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap", color: "inherit", textDecorationLine: "none", fontSize: "13px", fontWeight: 600, "&:hover": { textDecorationLine: "underline" }, "@media (max-width: 760px)": { maxWidth: "90px", fontSize: "12px" } },
  signOut: { display: "inline-flex", alignItems: "center", gap: "5px", flexShrink: 0, whiteSpace: "nowrap", border: 0, padding: "8px 0", color: "#dce6ee", backgroundColor: "transparent", fontSize: "12px", cursor: "pointer", "&:hover": { color: "#fff", textDecorationLine: "underline" } },
  content: { "@media (max-width: 760px)": { paddingBottom: "calc(68px + env(safe-area-inset-bottom))" } },
  mobileNav: {
    display: "none",
    "@media (max-width: 760px)": {
      display: "flex", position: "fixed", zIndex: 2, left: 0, right: 0, bottom: 0,
      minHeight: "68px", paddingBottom: "env(safe-area-inset-bottom)", backgroundColor: "#132c46",
      boxShadow: "0 -3px 14px rgba(15,35,56,.15)",
    },
  },
  mobileLink: {
    display: "flex", flex: 1, flexDirection: "column", alignItems: "center", justifyContent: "center",
    gap: "4px", minHeight: "68px", borderTop: "3px solid transparent", borderBottom: "3px solid transparent",
    color: "#b9c9d7", textDecorationLine: "none", fontSize: "11px", fontWeight: 600,
  },
});
