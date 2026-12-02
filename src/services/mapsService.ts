import { request } from "./authService";

export interface MapsToken {
  accessToken: string;
  expiresOnUtc: string;
  clientId: string;
}

export interface MapPin {
  kind: "race" | "lodging" | "item";
  sourceId: string | null;
  title: string;
  latitude: number;
  longitude: number;
}

let cachedToken: MapsToken | null = null;
let tokenRequest: Promise<MapsToken> | null = null;
const refreshWindowMs = 5 * 60 * 1000;

export function getMapsToken(): Promise<MapsToken> {
  if (cachedToken && Date.parse(cachedToken.expiresOnUtc) > Date.now() + refreshWindowMs)
    return Promise.resolve(cachedToken);
  if (!tokenRequest) {
    tokenRequest = request<MapsToken>("/api/maps/token", {}, true)
      .then((token) => {
        if (!token.accessToken || !token.clientId || !Number.isFinite(Date.parse(token.expiresOnUtc)))
          throw new Error("The Maps token response was incomplete.");
        cachedToken = token;
        return token;
      })
      .finally(() => { tokenRequest = null; });
  }
  return tokenRequest;
}

export function getMapPins(tripId: string, signal?: AbortSignal): Promise<MapPin[]> {
  return request(`/api/trips/${encodeURIComponent(tripId)}/map-pins`, { signal }, true);
}

export function getMapPinKey(pin: Pick<MapPin, "kind" | "sourceId">): string {
  return `${pin.kind}:${pin.sourceId ?? "race"}`;
}
