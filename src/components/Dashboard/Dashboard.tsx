import { ArrowDownRight, ArrowRight, Bike, CalendarDays, Footprints, MapPin, Plus, Settings2, Waves } from "lucide-react";
import { mergeClasses } from "@fluentui/react-components";
import type { AthleteProfile } from "../../types";
import { DISCIPLINES } from "../../types";
import { Brand } from "../Brand/Brand";
import { DashboardEmptyState } from "../DashboardEmptyState/DashboardEmptyState";
import { useDashboardStyles } from "./Dashboard.styles";

interface DashboardProps {
  profile: AthleteProfile;
  onSignOut: () => void;
  onPlanRace: () => void;
}

export function Dashboard({ profile, onSignOut, onPlanRace }: DashboardProps) {
  if (!profile.firstRace) {
    return <DashboardEmptyState profile={profile} onSignOut={onSignOut} onPlanRace={onPlanRace} />;
  }

  return <ExistingDashboard profile={profile} onSignOut={onSignOut} onPlanRace={onPlanRace} />;
}

function ExistingDashboard({ profile, onSignOut, onPlanRace }: DashboardProps) {
  const styles = useDashboardStyles();
  const sportIcons = [Footprints, Waves, Bike];
  const greetingName = profile.displayName || profile.email.split("@")[0].split(/[._-]/)[0];
  const firstRaceDate = profile.firstRace
    ? new Intl.DateTimeFormat(undefined, { dateStyle: "medium" })
      .format(new Date(`${profile.firstRace.date}T00:00:00`))
    : "";
  const firstRaceLocation = profile.firstRace?.city || firstRaceDate || "Still deciding";

  return (
    <div className={styles.shell}>
      <main className={styles.main}>
        <div className={styles.content}>
          <div className={styles.welcomeRow}>
            <div>
              <p className={styles.eyebrow}><span className={styles.eyebrowMark} /> YOUR RACE TRAVEL, IN RHYTHM</p>
              <h1 className={styles.welcomeTitle}>Good to have you, <em>{greetingName}.</em></h1>
              <p className={styles.welcomeSubtitle}>A little less logistics. A lot more looking forward.</p>
            </div>
            <div className={styles.seasonChip}><span className={styles.greenDot} /> YOUR ATHLETE PROFILE <ArrowDownRight size={14} /></div>
          </div>

          <section className={styles.hero}>
            <div className={styles.heroText}>
              <span className={styles.heroKicker}><span /> YOUR FIRST RACE</span>
              <h2 className={styles.heroTitle}>{profile.firstRace?.name ?? <>Your next race<br />starts <em>when you’re ready.</em></>}</h2>
              <p className={styles.heroDescription}>
                {profile.firstRace
                  ? `${firstRaceDate}${profile.firstRace.city ? ` · ${profile.firstRace.city}` : ""}`
                  : "No race added yet. You can decide when you’re ready."}
              </p>
              <div className={styles.heroLocation}>
                <MapPin size={15} />
                <span>{profile.firstRace?.city ? "RACE CITY" : profile.firstRace ? "RACE DATE" : "RACE STATUS"}</span>
                <strong>{firstRaceLocation}</strong>
              </div>
            </div>
            <div className={styles.heroVisual} aria-hidden="true">
              <div className={styles.sunDisc} />
              <div className={mergeClasses(styles.ridge, styles.ridgeBack)} />
              <div className={mergeClasses(styles.ridge, styles.ridgeFront)} />
              <div className={styles.heroRoute}><span /><i /><span /></div>
              <span className={mergeClasses(styles.visualText, styles.visualCaption)}>THE JOURNEY BEGINS</span>
            </div>
            <div className={styles.heroIndex}>TZ / 001</div>
          </section>

          <section className={styles.dashboardSection}>
            <div className={styles.sectionHeading}>
              <div><p className={styles.eyebrow}><span className={styles.eyebrowMark} /> YOUR STARTING POINT</p><h2>A few things about you.</h2></div>
              <button type="button" className={styles.editProfile} disabled title="Profile editing is coming soon"><Settings2 size={15} /> EDIT PROFILE</button>
            </div>
            <div className={styles.profileCards}>
              <article className={styles.infoCard}>
                <div className={styles.infoCardHeading}><span className={styles.infoIcon}><Footprints size={17} /></span><span>PRIMARY DISCIPLINES</span><span className={styles.cardCount}>{String(profile.disciplines.length).padStart(2, "0")}</span></div>
                <div className={styles.sportTags}>{profile.disciplines.map((discipline, index) => {
                  const SportIcon = sportIcons[index % sportIcons.length];
                  const label = DISCIPLINES.find((item) => item.value === discipline)?.label ?? discipline;
                  return <span className={styles.sportTag} key={discipline}><SportIcon size={14} />{label}</span>;
                })}</div>
              </article>
              <article className={styles.infoCard}>
                <div className={styles.infoCardHeading}><span className={styles.infoIcon}><CalendarDays size={17} /></span><span>FIRST RACE</span></div>
                <strong className={styles.locationValue}>{profile.firstRace?.name ?? "Still deciding"}</strong>
                <span className={styles.cardCaption}>
                  {profile.firstRace
                    ? `${firstRaceDate}${profile.firstRace.city ? ` · ${profile.firstRace.city}` : ""}`
                    : "ADD A RACE WHEN YOU’RE READY"}
                </span>
              </article>
            </div>
          </section>

          <section className={styles.nextStepCard}>
            <div className={styles.nextStepIcon}><Plus size={19} /></div>
            <div>
              <span className={styles.nextStepLabel}>{profile.firstRace ? "RACE ADDED" : "YOUR NEXT STEP"}</span>
              <h2>{profile.firstRace ? "Your first race is on the calendar." : "Still deciding?"}</h2>
              <p>
                {profile.firstRace
                  ? "Your race details are saved. Trip planning will be available when it’s ready."
                  : "No rush. You can add your first race whenever you’re ready."}
              </p>
            </div>
            <span className={styles.nextStepStatus}><span /> {profile.firstRace ? "RACE DETAILS SAVED" : "READY WHEN YOU ARE"}</span>
            <button type="button" className={styles.editProfile} onClick={onPlanRace}>Plan a race <ArrowRight size={15} /></button>
          </section>
          <footer className={styles.dashboardFooter}><Brand /><span>Built for the journey to your next start line.</span><button type="button" onClick={onSignOut}>SIGN OUT</button></footer>
        </div>
      </main>
    </div>
  );
}
