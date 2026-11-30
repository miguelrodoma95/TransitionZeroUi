import { useEffect, useState } from "react";
import { Navigate, Route, Routes, useNavigate } from "react-router-dom";
import { AuthPage } from "../components/AuthPage/AuthPage";
import { ForgotPasswordPage, ResetPasswordPage } from "../components/PasswordReset/PasswordResetPage";
import { AthleteOnboardingModal } from "../components/AthleteOnboardingModal/AthleteOnboardingModal";
import { Dashboard } from "../components/Dashboard/Dashboard";
import { ConfirmEmailPage } from "../components/ConfirmEmail/ConfirmEmailPage";
import { RacePicker } from "../components/RacePicker/RacePicker";
import { CreateTrip } from "../components/Trip/CreateTrip";
import { TripLanding } from "../components/Trip/TripLanding";
import { MyTrips } from "../components/Trip/MyTrips";
import type { RaceIntent } from "../components/RacePicker/RacePicker";
import { getProfile, saveProfile, completeOnboarding } from "../services/profileService";
import { getAuthErrorMessage, getSignedInEmail, logout } from "../services/authService";
import type { AthleteProfile } from "../types";
import { useAppStyles, useGlobalStyles } from "./App.styles";

export default function App() {
  useGlobalStyles();
  const styles = useAppStyles();
  const [profile, setProfile] = useState<AthleteProfile | null>(null);
  const [loadingProfile, setLoadingProfile] = useState(() => Boolean(getSignedInEmail()));
  const [profileError, setProfileError] = useState("");
  const [retry, setRetry] = useState(0);
  const navigate = useNavigate();

  useEffect(() => {
    if (!getSignedInEmail()) return;
    let active = true;
    setLoadingProfile(true);
    setProfileError("");
    getProfile().then((saved) => {
      if (active) setProfile(saved);
    }).catch((error: unknown) => {
      if (active) setProfileError(getAuthErrorMessage(error));
    }).finally(() => {
      if (active) setLoadingProfile(false);
    });
    return () => { active = false; };
  }, [retry]);

  const handleAuthenticated = async (_email: string) => {
    const saved = await getProfile();
    setProfile(saved);
    navigate("/dashboard");
  };

  const handleOnboardingComplete = async (selection?: { raceId: string; intent: RaceIntent }) => {
    const saved = await completeOnboarding();
    setProfile(saved);
    if (selection?.intent === "plan") {
      navigate(`/trips/new?raceId=${encodeURIComponent(selection.raceId)}`);
    } else {
      // TODO: Persist tracked race selections when the tracker is available.
      navigate("/dashboard");
    }
  };

  const handleSignOut = () => {
    setProfile(null);
    void logout().catch(() => {
      console.error("The API could not confirm sign-out; local credentials were cleared.");
    }).finally(() => navigate("/sign-in"));
  };

  if (loadingProfile) return <div role="status">Loading your profile...</div>;
  if (profileError) return <div role="alert">{profileError} <button type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button> <button type="button" onClick={() => { setProfileError(""); handleSignOut(); }}>Sign out</button></div>;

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
            getSignedInEmail() === profile?.email.toLowerCase() && profile?.onboardingCompleted ? (
              <Dashboard profile={profile} onSignOut={handleSignOut} onPlanRace={() => navigate("/races")} />
            ) : (
              <Navigate to="/sign-in" replace />
            )
          }
        />
        <Route
          path="/races"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile?.onboardingCompleted ? (
            <main className={styles.racePage}>
              <RacePicker variant="dashboard" onSelect={async (raceId, intent) => {
                if (intent === "plan") {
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
          path="/trips"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile?.onboardingCompleted ? (
            <MyTrips />
          ) : <Navigate to="/sign-in" replace />}
        />
        <Route
          path="/trips/new"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile?.onboardingCompleted ? (
            <CreateTrip />
          ) : <Navigate to="/sign-in" replace />}
        />
        <Route
          path="/trips/:id"
          element={getSignedInEmail() === profile?.email.toLowerCase() && profile?.onboardingCompleted ? (
            <TripLanding />
          ) : <Navigate to="/sign-in" replace />}
        />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
      {profile && !profile.onboardingCompleted && (
        <AthleteOnboardingModal
          profile={profile}
          onSave={async (displayName, disciplines) => { setProfile(await saveProfile(displayName, disciplines)); }}
          onComplete={handleOnboardingComplete}
          onDismiss={() => {
            setProfile(null);
            navigate("/sign-in");
          }}
        />
      )}
    </div>
  );
}
