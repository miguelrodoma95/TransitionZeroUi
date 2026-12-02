import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import type { AthleteProfile, Discipline } from "../../types";
import { DISCIPLINES } from "../../types";
import { deleteProfile, saveProfile } from "../../services/profileService";
import { useProfilePageStyles } from "./ProfilePage.styles";

export function ProfilePage({ profile, onProfileSaved, onAccountDeleted }: {
  profile: AthleteProfile;
  onProfileSaved: (profile: AthleteProfile) => void;
  onAccountDeleted: () => void;
}) {
  const styles = useProfilePageStyles();
  const [displayName, setDisplayName] = useState(profile.displayName ?? "");
  const [disciplines, setDisciplines] = useState<Discipline[]>(profile.disciplines);
  const [homeAirport, setHomeAirport] = useState(profile.homeAirport ?? "");
  const [error, setError] = useState("");
  const [saved, setSaved] = useState(false);
  const [saving, setSaving] = useState(false);
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const [deleteText, setDeleteText] = useState("");
  const [deleting, setDeleting] = useState(false);

  useEffect(() => {
    setDisplayName(profile.displayName ?? "");
    setDisciplines(profile.disciplines);
    setHomeAirport(profile.homeAirport ?? "");
  }, [profile]);

  useEffect(() => {
    if (!saved) return;
    const timeout = window.setTimeout(() => setSaved(false), 2200);
    return () => window.clearTimeout(timeout);
  }, [saved]);

  const disciplinesUnchanged = disciplines.length === profile.disciplines.length &&
    disciplines.every((discipline) => profile.disciplines.includes(discipline));
  const dirty = displayName !== (profile.displayName ?? "") ||
    homeAirport !== (profile.homeAirport ?? "") || !disciplinesUnchanged;

  const toggleDiscipline = (discipline: Discipline) => {
    setDisciplines((selected) => selected.includes(discipline)
      ? selected.filter((item) => item !== discipline) : [...selected, discipline]);
    setError("");
    setSaved(false);
  };

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSaving(true);
    setError("");
    setSaved(false);
    try {
      const updated = await saveProfile(displayName, disciplines, homeAirport);
      onProfileSaved(updated);
      setSaved(true);
    } catch (saveError: unknown) {
      setError(saveError instanceof Error ? saveError.message : "We couldn't save your changes. Please try again.");
    } finally {
      setSaving(false);
    }
  };

  const confirmDelete = async () => {
    setDeleting(true);
    setError("");
    try {
      await deleteProfile();
      onAccountDeleted();
    } catch (deleteError: unknown) {
      setError(deleteError instanceof Error ? deleteError.message : "We couldn't delete your account. Please try again.");
      setDeleting(false);
    }
  };

  return (
    <main className={styles.page}>
      <header className={styles.heading}>
        <p className={styles.eyebrow}>ACCOUNT SETTINGS</p>
        <h1>Your profile</h1>
        <p>Update the details used across your TransitionZero account.</p>
      </header>

      <form className={styles.form} onSubmit={(event) => { void submit(event); }}>
        <div className={styles.field}>
          <label htmlFor="profile-display-name">Display name (optional)</label>
          <input id="profile-display-name" name="displayName" type="text" autoComplete="name"
            value={displayName} onChange={(event) => { setDisplayName(event.target.value); setError(""); setSaved(false); }} />
        </div>

        <div className={styles.field}>
          <span className={styles.fieldLabel}>Email</span>
          <p className={styles.readOnly} aria-label="Email address">{profile.email}</p>
        </div>

        <fieldset className={styles.disciplineField}>
          <legend>Primary disciplines</legend>
          <div className={styles.disciplineGrid}>
            {DISCIPLINES.map(({ value, label }) => {
              const selected = disciplines.includes(value);
              return <label key={value} className={`${styles.disciplineOption} ${selected ? styles.disciplineOptionSelected : ""}`}>
                <input type="checkbox" value={value} checked={selected} onChange={() => toggleDiscipline(value)} />
                <span className={`${styles.disciplineCheck} ${selected ? styles.disciplineCheckSelected : ""}`} aria-hidden="true" />
                <span>{label}</span>
              </label>;
            })}
          </div>
        </fieldset>

        <div className={styles.field}>
          <label htmlFor="profile-home-airport">Home airport (optional)</label>
          <input id="profile-home-airport" name="homeAirport" type="text" autoComplete="off"
            value={homeAirport} onChange={(event) => { setHomeAirport(event.target.value); setError(""); setSaved(false); }} />
        </div>

        {error && <p className={styles.error} role="alert">{error}</p>}
        <div className={styles.saveRow}>
          {saved && <p className={styles.success} role="status">Changes saved.</p>}
          <button type="submit" className={styles.saveButton} disabled={!dirty || saving}>
            {saving ? "Saving..." : "Save changes"}
          </button>
        </div>
      </form>

      <section className={styles.dangerZone} aria-labelledby="delete-account-heading">
        <p className={styles.dangerEyebrow}>DANGER ZONE</p>
        <h2 id="delete-account-heading">Delete account</h2>
        <p className={styles.dangerCopy}>
          This permanently deletes your account and all trips, tracker entries, and data. This cannot be undone.
        </p>
        {!confirmingDelete ? (
          <button type="button" className={styles.deleteButton} onClick={() => { setConfirmingDelete(true); setError(""); }}>
            Delete account
          </button>
        ) : (
          <div className={styles.confirmation}>
            <label htmlFor="delete-account-confirm">Type DELETE to confirm</label>
            <input id="delete-account-confirm" type="text" value={deleteText} autoComplete="off"
              onChange={(event) => { setDeleteText(event.target.value); setError(""); }} />
            <div className={styles.confirmActions}>
              <button type="button" className={styles.cancelButton} disabled={deleting} onClick={() => {
                setConfirmingDelete(false);
                setDeleteText("");
              }}>Cancel</button>
              <button type="button" className={styles.deleteButton} disabled={deleteText !== "DELETE" || deleting}
                onClick={() => { void confirmDelete(); }}>{deleting ? "Deleting..." : "Confirm deletion"}</button>
            </div>
          </div>
        )}
      </section>
    </main>
  );
}
