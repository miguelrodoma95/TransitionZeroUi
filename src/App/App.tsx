import { useEffect, useState } from "react";
import { Navigate, Outlet, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { DashboardSkeleton, ProfileSkeleton, TrackerPageSkeleton, TripDetailPageSkeleton, TripsPageSkeleton } from "../components/Skeleton/PageSkeletons";
import { AuthPage } from "../components/AuthPage/AuthPage";
import { ForgotPasswordPage, ResetPasswordPage } from "../components/PasswordReset/PasswordResetPage";
import { AthleteOnboardingModal } from "../components/AthleteOnboardingModal/AthleteOnboardingModal";
import { Dashboard } from "../components/Dashboard/Dashboard";
import { ConfirmEmailPage } from "../components/ConfirmEmail/ConfirmEmailPage";
import { RacePicker } from "../components/RacePicker/RacePicker";
import { CreateTrip } from "../components/Trip/CreateTrip";
import { TripLanding } from "../components/Trip/TripLanding";
import { MyTrips } from "../components/Trip/MyTrips";
import { AppShell } from "../components/AppShell/AppShell";
import { RaceTracker } from "../components/RaceTracker/RaceTracker";
import { ProfilePage } from "../components/ProfilePage/ProfilePage";
import type { RaceIntent } from "../components/RacePicker/RacePicker";
import { getProfile, saveProfile, completeOnboarding } from "../services/profileService";
import { AuthApiError, clearSession, getSignedInEmail, logout, refreshIfNeeded, SESSION_EXPIRED_EVENT, SessionExpiredError } from "../services/authService";
import { createTrackerEntry } from "../services/trackerService";
import type { AthleteProfile } from "../types";
import { useAppStyles, useGlobalStyles } from "./App.styles";

function LoadingShell({ email, onSignOut }: { email: string; onSignOut: () => void }) {
  const { pathname } = useLocation();
  const stub: AthleteProfile = { email, displayName: null, disciplines: [], homeAirport: null, onboardingCompleted: true };
  const page = pathname === "/profile" ? <ProfileSkeleton />
    : pathname === "/trips" ? <TripsPageSkeleton />
    : pathname === "/tracker" ? <TrackerPageSkeleton />
    : pathname.startsWith("/trips/") ? <TripDetailPageSkeleton />
    : <DashboardSkeleton />;
  return <AppShell profile={stub} onSignOut={onSignOut}>{page}</AppShell>;
}

export default function App() {
  useGlobalStyles();
  const styles = useAppStyles();
  const [profile, setProfile] = useState<AthleteProfile | null>(null);
  const [loadingProfile, setLoadingProfile] = useState(() => Boolean(getSignedInEmail()));
  const [profileError, setProfileError] = useState("");
  const [retry, setRetry] = useState(0);
  const navigate = useNavigate();

  useEffect(() => {
    const handleExpired = () => {
      setProfile(null);
      setProfileError("");
      setLoadingProfile(false);
      navigate("/sign-in", { replace: true, state: { sessionExpired: true } });
    };
    const handleFocus = () => {
      if (getSignedInEmail()) void refreshIfNeeded().catch((error: unknown) => {
        if (!(error instanceof SessionExpiredError)) {
          console.error("Could not refresh the session.", error);
        }
      });
    };
    window.addEventListener(SESSION_EXPIRED_EVENT, handleExpired);
    window.addEventListener("focus", handleFocus);
    return () => {
      window.removeEventListener(SESSION_EXPIRED_EVENT, handleExpired);
      window.removeEventListener("focus", handleFocus);
    };
  }, [navigate]);

  useEffect(() => {
    if (!getSignedInEmail()) return;
    let active = true;
    setLoadingProfile(true);
    setProfileError("");
    getProfile().then((saved) => {
      if (active) setProfile(saved);
    }).catch((error: unknown) => {
      if (active && !(error instanceof SessionExpiredError)) setProfileError("We couldn't load your profile. Please try again.");
    }).finally(() => {
      if (active) setLoadingProfile(false);
    });
    return () => { active = false; };
  }, [retry]);

  const handleAuthenticated = async (_email: string) => {
    setLoadingProfile(true);
    navigate("/dashboard");
    try {
      const saved = await getProfile();
      setProfile(saved);
    } catch (error) {
      if (!(error instanceof SessionExpiredError)) setProfileError("We couldn't load your profile. Please try again.");
    } finally {
      setLoadingProfile(false);
    }
  };

  const handleAccountDeleted = () => {
    clearSession();
    setProfile(null);
    navigate("/sign-in", { replace: true });
  };

  const handleOnboardingComplete = async (selection?: { raceId: string; intent: RaceIntent }) => {
    if (selection?.intent === "track") await trackRace(selection.raceId);
    const saved = await completeOnboarding();
    setProfile(saved);
    if (selection?.intent === "plan") {
      navigate(`/trips/new?raceId=${encodeURIComponent(selection.raceId)}`);
    } else navigate(selection?.intent === "track" ? "/tracker" : "/dashboard");
  };

  const trackRace = async (raceId: string) => {
    try {
      await createTrackerEntry(raceId);
    } catch (error) {
      if (!(error instanceof AuthApiError && error.status === 409)) throw error;
    }
  };

  const handleSignOut = () => {
    setProfile(null);
    void logout().catch(() => {
      console.error("The API could not confirm sign-out; local credentials were cleared.");
    }).finally(() => navigate("/sign-in"));
  };

  if (loadingProfile) return <LoadingShell email={getSignedInEmail() ?? ""} onSignOut={handleSignOut} />;
  if (profileError) return <div role="alert">{profileError} <button type="button" onClick={() => setRetry((value) => value + 1)}>Try again</button> <button type="button" onClick={() => { setProfileError(""); handleSignOut(); }}>Sign out</button></div>;

  const authenticated = Boolean(profile?.onboardingCompleted) && getSignedInEmail() === profile?.email.toLowerCase();

  return (
    <div className={styles.root}>
      <Routes>
        <Route
          path="/"
          element={<Navigate to={authenticated ? "/dashboard" : "/sign-in"} replace />}
        />
        <Route
          path="/sign-in"
          element={authenticated ? <Navigate to="/dashboard" replace /> : <AuthPage mode="sign-in" onAuthenticated={handleAuthenticated} />}
        />
        <Route
          path="/sign-up"
          element={<AuthPage mode="sign-up" onAuthenticated={handleAuthenticated} />}
        />
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="/reset-password" element={<ResetPasswordPage />} />
        <Route path="/confirm-email" element={<ConfirmEmailPage />} />
        <Route element={authenticated && profile ? (
          <AppShell profile={profile} onSignOut={handleSignOut}><Outlet /></AppShell>
        ) : <Navigate to="/sign-in" replace />}>
          <Route path="/dashboard" element={profile && <Dashboard profile={profile} onPlanRace={() => navigate("/races")} />} />
          <Route path="/races" element={
            <main className={styles.racePage}>
              <RacePicker variant="dashboard" onOpenTrip={(id) => navigate(`/trips/${encodeURIComponent(id)}`)} onSelect={async (raceId, intent) => {
                if (intent === "plan") {
                  navigate(`/trips/new?raceId=${encodeURIComponent(raceId)}`);
                } else {
                  await trackRace(raceId);
                  navigate("/tracker");
                }
              }} />
            </main>
          } />
          <Route path="/trips" element={<MyTrips />} />
          <Route path="/tracker" element={<RaceTracker />} />
          <Route path="/profile" element={profile && <ProfilePage profile={profile} onProfileSaved={setProfile} onAccountDeleted={handleAccountDeleted} />} />
          <Route path="/trips/new" element={<CreateTrip />} />
          <Route path="/trips/:id" element={profile && <TripLanding profile={profile} onProfileChange={setProfile} />} />
          <Route path="/trips/:id/travel" element={profile && <TripLanding profile={profile} onProfileChange={setProfile} travelTab />} />
          <Route path="/trips/:id/itinerary" element={profile && <TripLanding profile={profile} onProfileChange={setProfile} itineraryTab />} />
          <Route path="/trips/:id/gear" element={profile && <TripLanding profile={profile} onProfileChange={setProfile} gearTab />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
      {profile && !profile.onboardingCompleted && (
        <AthleteOnboardingModal
          profile={profile}
          onSave={async (displayName, disciplines) => { setProfile(await saveProfile(displayName, disciplines)); }}
          onComplete={handleOnboardingComplete}
          onOpenTrip={async (id) => { navigate(`/trips/${encodeURIComponent(id)}`); }}
          onDismiss={() => {
            setProfile(null);
            navigate("/sign-in");
          }}
        />
      )}
    </div>
  );
}
