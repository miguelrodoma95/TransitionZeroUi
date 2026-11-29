import { useState } from "react";
import { Navigate, Route, Routes, useNavigate } from "react-router-dom";
import { AuthPage } from "../components/AuthPage/AuthPage";
import { ForgotPasswordPage, ResetPasswordPage } from "../components/PasswordReset/PasswordResetPage";
import { AthleteOnboardingModal } from "../components/AthleteOnboardingModal/AthleteOnboardingModal";
import { Dashboard } from "../components/Dashboard/Dashboard";
import { ConfirmEmailPage } from "../components/ConfirmEmail/ConfirmEmailPage";
import { RacePicker } from "../components/RacePicker/RacePicker";
import type { RaceIntent } from "../components/RacePicker/RacePicker";
import { getSavedProfile, saveProfile } from "../services/mockAuth";
import { getSignedInEmail, logout } from "../services/authService";
import type { AthleteProfile } from "../types";
import { useAppStyles, useGlobalStyles } from "./App.styles";

export default function App() {
  useGlobalStyles();
  const styles = useAppStyles();
  const [profile, setProfile] = useState<AthleteProfile | null>(getSavedProfile);
  const [onboardingEmail, setOnboardingEmail] = useState<string | null>(null);
  const navigate = useNavigate();

  const handleAuthenticated = (email: string) => {
    const savedProfile = getSavedProfile();
    if (savedProfile?.email.toLowerCase() === email.toLowerCase()) {
      setProfile(savedProfile);
      navigate("/dashboard");
      return;
    }

    setProfile(null);
    setOnboardingEmail(email);
  };

  const handleOnboardingComplete = (newProfile: AthleteProfile, selection?: { raceId: string; intent: RaceIntent }) => {
    saveProfile(newProfile);
    setProfile(newProfile);
    setOnboardingEmail(null);
    if (selection?.intent === "plan") {
      // TODO: Replace the trip-planning stub when trip creation is available.
      navigate(`/trips/new?raceId=${encodeURIComponent(selection.raceId)}`);
    } else {
      // TODO: Persist tracked race selections when the tracker is available.
      navigate("/dashboard");
    }
  };

  const handleSignOut = () => {
    void logout().catch(() => {
      console.error("The API could not confirm sign-out; local credentials were cleared.");
    }).finally(() => navigate("/sign-in"));
  };

  return (
    <div className={styles.root}>
      <Routes>
        <Route
          path="/"
          element={<Navigate to={getSignedInEmail() ? "/dashboard" : "/sign-in"} replace />}
        />
        <Route
          path="/sign-in"
          element={<AuthPage mode="sign-in" onAuthenticated={handleAuthenticated} />}
        />
        <Route
          path="/sign-up"
          element={<AuthPage mode="sign-up" onAuthenticated={handleAuthenticated} />}
        />
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="/reset-password" element={<ResetPasswordPage />} />
        <Route path="/confirm-email" element={<ConfirmEmailPage />} />
        <Route
          path="/dashboard"
          element={
            getSignedInEmail() === profile?.email.toLowerCase() && profile ? (
              <Dashboard profile={profile} onSignOut={handleSignOut} onPlanRace={() => navigate("/races")} />
            ) : (
              <Navigate to="/sign-in" replace />
            )
          }
        />
        <Route
          path="/races"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile ? (
            <main className={styles.racePage}>
              <RacePicker variant="dashboard" onSelect={async (raceId, intent) => {
                if (intent === "plan") {
                  // TODO: Replace the trip-planning stub when trip creation is available.
                  navigate(`/trips/new?raceId=${encodeURIComponent(raceId)}`);
                } else {
                  // TODO: Persist the tracked race when the tracker is available.
                  void raceId;
                }
              }} />
            </main>
          ) : <Navigate to="/sign-in" replace />}
        />
        <Route
          path="/trips/new"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile ? (
            <main className={styles.tripStub}>
              <h1>Trip planning is coming soon.</h1>
              <p>Your selected race will be used when trip creation is available.</p>
              <button type="button" onClick={() => navigate("/races")}>Back to races</button>
            </main>
          ) : <Navigate to="/sign-in" replace />}
        />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
      {onboardingEmail && (
        <AthleteOnboardingModal
          email={onboardingEmail}
          onComplete={handleOnboardingComplete}
          onDismiss={() => {
            setOnboardingEmail(null);
            navigate("/sign-in");
          }}
        />
      )}
    </div>
  );
}
