export const DISCIPLINES = [
  { value: "run", label: "Run" },
  { value: "triathlon", label: "Triathlon" },
  { value: "hyrox", label: "HYROX" },
  { value: "cycling", label: "Cycling" },
  { value: "swim", label: "Open-Water Swim" },
] as const;

export type Discipline = (typeof DISCIPLINES)[number]["value"];

export interface FirstRace {
  name: string;
  date: string;
  city?: string;
}

export interface OnboardingPayload {
  displayName: string | null;
  disciplines: Discipline[];
  firstRace?: FirstRace;
}

export interface AthleteProfile extends OnboardingPayload {
  email: string;
  onboardingCompleted: boolean;
  homeAirport: string | null;
}

export type AuthMode = "sign-in" | "sign-up";
