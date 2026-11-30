import { useEffect, useRef, useState } from "react";
import { ArrowLeft, ArrowRight } from "lucide-react";
import { mergeClasses } from "@fluentui/react-components";
import type { FormEvent } from "react";
import type { AthleteProfile, Discipline, OnboardingPayload } from "../../types";
import { DISCIPLINES } from "../../types";
import { Brand } from "../Brand/Brand";
import { RacePicker } from "../RacePicker/RacePicker";
import type { RaceIntent } from "../RacePicker/RacePicker";
import { useAthleteOnboardingStyles } from "./AthleteOnboardingModal.styles";

interface AthleteOnboardingModalProps {
  email: string;
  onComplete: (profile: AthleteProfile, selection?: { raceId: string; intent: RaceIntent }) => void;
  onDismiss: () => void;
}

// TODO: Wire onboarding to its API when available.
async function completeOnboarding(payload: OnboardingPayload): Promise<void> {
  void payload;
}

export function AthleteOnboardingModal({ email, onComplete, onDismiss }: AthleteOnboardingModalProps) {
  const styles = useAthleteOnboardingStyles();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const suppressCloseRef = useRef(false);
  const [step, setStep] = useState<1 | 2>(1);
  const [displayName, setDisplayName] = useState("");
  const [disciplines, setDisciplines] = useState<Discipline[]>([]);
  const [error, setError] = useState("");
  const [completing, setCompleting] = useState(false);

  useEffect(() => {
    const dialog = dialogRef.current;
    suppressCloseRef.current = false;
    if (dialog && !dialog.open) dialog.showModal();
    return () => {
      if (dialog?.open) {
        suppressCloseRef.current = true;
        dialog.close();
      }
    };
  }, []);

  const toggleDiscipline = (discipline: Discipline) => {
    setDisciplines((selected) => selected.includes(discipline)
      ? selected.filter((item) => item !== discipline) : [...selected, discipline]);
    setError("");
  };

  const finish = async (selection?: { raceId: string; intent: RaceIntent }) => {
    const payload: OnboardingPayload = {
      ...(displayName.trim() ? { displayName: displayName.trim() } : {}),
      disciplines,
    };
    setCompleting(true);
    setError("");
    try {
      await completeOnboarding(payload);
      suppressCloseRef.current = true;
      onComplete({ email, ...payload }, selection);
    } catch (completionError: unknown) {
      setError(completionError instanceof Error ? completionError.message : "We couldn't finish onboarding. Please try again.");
      throw completionError;
    } finally {
      setCompleting(false);
    }
  };

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (disciplines.length === 0) {
      setError("Choose at least one discipline to continue.");
      return;
    }
    setError("");
    setStep(2);
  };

  return (
    <dialog
      className={mergeClasses(styles.dialog, step === 2 && styles.pickerDialog)}
      ref={dialogRef}
      aria-labelledby="onboarding-title"
      aria-describedby="onboarding-description"
      onClose={() => {
        if (!suppressCloseRef.current && !dialogRef.current?.open) onDismiss();
      }}
    >
      <div className={mergeClasses(styles.card, step === 2 && styles.pickerCard)}>
        <div className={styles.top}>
          <Brand slate />
          <span className={styles.stepCount}>STEP <strong>0{step}</strong> / 02</span>
        </div>
        <div className={styles.progress}><span className={mergeClasses(step === 2 && styles.progressComplete)} /></div>
        {step === 1 ? (
          <>
            <div className={styles.heading}>
              <p className={styles.eyebrow}><span className={styles.eyebrowMark} /> ATHLETE PROFILE</p>
              <h2 id="onboarding-title">Let’s make it <em>personal.</em></h2>
              <p id="onboarding-description">Tell us what you race.</p>
            </div>
            <form className={styles.form} onSubmit={submit} noValidate>
              <div className={styles.field}>
                <label htmlFor="display-name">Display name <span>OPTIONAL</span></label>
                <input autoFocus id="display-name" name="display-name" type="text" autoComplete="name"
                  placeholder="e.g. Alex Morgan" value={displayName}
                  onChange={(event) => { setDisplayName(event.target.value); setError(""); }} />
              </div>
              <fieldset>
                <legend>Primary disciplines <span>SELECT ALL THAT APPLY</span></legend>
                <div className={styles.disciplineGrid}>
                  {DISCIPLINES.map(({ value, label }) => {
                    const selected = disciplines.includes(value);
                    return <label key={value} className={mergeClasses(styles.disciplineOption, selected && styles.disciplineOptionSelected)}>
                      <input type="checkbox" value={value} checked={selected} onChange={() => toggleDiscipline(value)} />
                      <span className={mergeClasses(styles.disciplineCheck, selected && styles.disciplineCheckSelected)} aria-hidden="true" />
                      <span>{label}</span>
                    </label>;
                  })}
                </div>
              </fieldset>
              {error && <p className={styles.error} role="alert">{error}</p>}
              <div className={styles.actions}>
                <button className={styles.submit} type="submit" disabled={disciplines.length === 0}>Continue <ArrowRight size={17} /></button>
              </div>
              <p className={styles.footnote}>You can always update these details later.</p>
            </form>
          </>
        ) : (
          <>
            <RacePicker variant="onboarding" onSelect={(raceId, intent) => finish({ raceId, intent })} />
            {error && <p className={styles.error} role="alert">{error}</p>}
            <div className={styles.pickerFooter}>
              <button className={styles.backButton} type="button" disabled={completing} onClick={() => { setError(""); setStep(1); }}>
                <ArrowLeft size={16} /> Back
              </button>
              <button className={styles.skipButton} type="button" disabled={completing} onClick={() => { void finish().catch(() => undefined); }}>
                I'm still deciding
              </button>
            </div>
          </>
        )}
        <button className={styles.close} type="button" aria-label="Close onboarding" onClick={() => {
          suppressCloseRef.current = true;
          dialogRef.current?.close();
          onDismiss();
        }}><span aria-hidden="true">×</span></button>
      </div>
    </dialog>
  );
}
