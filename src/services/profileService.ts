import type { AthleteProfile, Discipline } from "../types";
import { request } from "./authService";

export function getProfile(): Promise<AthleteProfile> {
  return request<AthleteProfile>("/api/profile", {}, true);
}

export function saveProfile(
  displayName: string | null,
  disciplines: Discipline[],
  homeAirport?: string | null,
): Promise<AthleteProfile> {
  return request<AthleteProfile>("/api/profile", {
    method: "PUT",
    body: JSON.stringify({
      displayName,
      disciplines,
      ...(homeAirport !== undefined ? { homeAirport } : {}),
    }),
  }, true);
}

export function deleteProfile(): Promise<void> {
  return request<void>("/api/profile", { method: "DELETE" }, true);
}

export function saveHomeAirport(profile: AthleteProfile, homeAirport: string): Promise<AthleteProfile> {
  return request<AthleteProfile>("/api/profile", {
    method: "PUT",
    body: JSON.stringify({ displayName: profile.displayName, disciplines: profile.disciplines, homeAirport }),
  }, true);
}

export function completeOnboarding(): Promise<AthleteProfile> {
  return request<AthleteProfile>("/api/profile/complete-onboarding", { method: "POST" }, true);
}
