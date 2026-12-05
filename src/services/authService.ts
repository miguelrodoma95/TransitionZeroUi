const ACCESS_TOKEN_KEY = "transitionzero.auth.access-token";
const REFRESH_TOKEN_KEY = "transitionzero.auth.refresh-token";
const EXPIRES_AT_KEY = "transitionzero.auth.expires-at";
const EMAIL_KEY = "transitionzero.auth.email";
const PENDING_CONFIRMATION_EMAIL_KEY = "transitionzero.auth.pending-confirmation-email";
const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? "").replace(/\/$/, "");
const REFRESH_WINDOW_MS = 2 * 60 * 1000;
export const SESSION_EXPIRED_EVENT = "transitionzero:session-expired";
let refreshInFlight: Promise<void> | null = null;

interface TokenResponse {
  accessToken: string;
  refreshToken: string;
  expiresIn: number;
  tokenType: string;
}

export interface AuthInfo {
  email: string;
  isEmailConfirmed: boolean;
}

interface ApiProblem {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
  existingTripId?: unknown;
}

export class AuthApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly detail?: string,
    public readonly existingTripId?: string,
  ) {
    super(message);
    this.name = "AuthApiError";
  }
}

export class EmailNotConfirmedError extends AuthApiError {
  constructor() {
    super("Confirm your email address before signing in.", 401, "NotAllowed");
    this.name = "EmailNotConfirmedError";
  }
}

export class InvalidCredentialsError extends AuthApiError {
  constructor() {
    super("Invalid email or password.", 401);
    this.name = "InvalidCredentialsError";
  }
}

export class SessionExpiredError extends Error {
  constructor() {
    super("Your session expired. Sign in again to continue.");
    this.name = "SessionExpiredError";
  }
}

function getApiUrl(path: string): string {
  if (!API_BASE_URL) {
    throw new Error("VITE_API_BASE_URL is not configured.");
  }
  return `${API_BASE_URL}${path}`;
}

async function readProblem(response: Response): Promise<ApiProblem> {
  try {
    return await response.json() as ApiProblem;
  } catch {
    return {};
  }
}

export async function request<T>(
  path: string,
  options: RequestInit = {},
  authenticated = false,
): Promise<T> {
  const headers = new Headers(options.headers);
  if (options.body && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }
  if (authenticated) await refreshIfNeeded();

  const send = () => {
    const token = authenticated ? window.localStorage.getItem(ACCESS_TOKEN_KEY) : null;
    if (authenticated) {
      if (token) headers.set("Authorization", `Bearer ${token}`);
      else headers.delete("Authorization");
    }
    return { token, response: fetch(getApiUrl(path), { ...options, headers, credentials: "omit" }) };
  };

  const first = send();
  let response = await first.response;
  if (authenticated && response.status === 401) {
    await response.body?.cancel();
    if (first.token === window.localStorage.getItem(ACCESS_TOKEN_KEY)) await refresh();
    response = await send().response;
  }

  if (!response.ok) {
    const problem = await readProblem(response);
    const detail = problem.detail ?? Object.values(problem.errors ?? {}).flat().join(" ");
    throw new AuthApiError(detail || problem.title || "The request could not be completed.", response.status, problem.detail,
      typeof problem.existingTripId === "string" ? problem.existingTripId : undefined);
  }

  if (response.status === 204) return undefined as T;
  if (!response.headers.get("content-type")?.includes("application/json")) {
    await response.body?.cancel();
    return undefined as T;
  }
  const body = await response.text();
  return body ? JSON.parse(body) as T : undefined as T;
}

function storeTokens(tokens: TokenResponse, email: string): void {
  if (!tokens.accessToken || !tokens.refreshToken || !Number.isFinite(tokens.expiresIn) || tokens.expiresIn <= 0) {
    throw new Error("The authentication service returned invalid tokens.");
  }
  window.localStorage.setItem(ACCESS_TOKEN_KEY, tokens.accessToken);
  window.localStorage.setItem(REFRESH_TOKEN_KEY, tokens.refreshToken);
  window.localStorage.setItem(EXPIRES_AT_KEY, String(Date.now() + tokens.expiresIn * 1000));
  window.localStorage.setItem(EMAIL_KEY, email.trim().toLowerCase());
}

export function getSignedInEmail(): string | null {
  return window.localStorage.getItem(EMAIL_KEY);
}

export function getPendingConfirmationEmail(): string {
  return window.localStorage.getItem(PENDING_CONFIRMATION_EMAIL_KEY) ?? "";
}

export async function register(email: string, password: string): Promise<void> {
  const normalizedEmail = email.trim().toLowerCase();
  window.localStorage.setItem(PENDING_CONFIRMATION_EMAIL_KEY, normalizedEmail);

  try {
    await request<void>("/api/auth/register", {
      method: "POST",
      body: JSON.stringify({ email: normalizedEmail, password }),
    });
  } catch (error) {
    if (error instanceof AuthApiError) return;
    throw error;
  }
}

function getErrorMessage(error: unknown): string {
  if (error instanceof AuthApiError) {
    if (error.status === 401) return "The request could not be completed. Please try again.";
    if (error.status >= 500) {
      return "Something went wrong on our side. Please try again in a moment.";
    }
    if (error.status === 400) {
      return error.message;
    }
    return error.message;
  }
  return "We couldn't reach the service. Check your connection and try again.";
}

export function getAuthErrorMessage(error: unknown): string {
  return getErrorMessage(error);
}

export async function login(email: string, password: string): Promise<void> {
  const normalizedEmail = email.trim().toLowerCase();
  try {
    const tokens = await request<TokenResponse>("/api/auth/login?useCookies=false", {
      method: "POST",
      body: JSON.stringify({ email: normalizedEmail, password }),
    });
    storeTokens(tokens, normalizedEmail);
  } catch (error) {
    if (error instanceof AuthApiError && error.status === 401 && error.detail === "NotAllowed") {
      window.localStorage.setItem(PENDING_CONFIRMATION_EMAIL_KEY, normalizedEmail);
      throw new EmailNotConfirmedError();
    }
    if (error instanceof AuthApiError && error.status === 401) throw new InvalidCredentialsError();
    throw error;
  }
}

function expireSession(): never {
  clearSession();
  window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT));
  throw new SessionExpiredError();
}

export function refresh(): Promise<void> {
  if (refreshInFlight) return refreshInFlight;
  const originalToken = window.localStorage.getItem(REFRESH_TOKEN_KEY);
  const originalEmail = getSignedInEmail();
  const performRefresh = async () => {
    const refreshToken = window.localStorage.getItem(REFRESH_TOKEN_KEY);
    const email = getSignedInEmail();
    if (refreshToken !== originalToken || email !== originalEmail) return;
    if (!refreshToken || !email) expireSession();
    try {
      const tokens = await request<TokenResponse>("/api/auth/refresh", {
        method: "POST",
        body: JSON.stringify({ refreshToken }),
      });
      if (window.localStorage.getItem(REFRESH_TOKEN_KEY) !== refreshToken || getSignedInEmail() !== email) {
        throw new SessionExpiredError();
      }
      storeTokens(tokens, email);
    } catch (error) {
      if (error instanceof AuthApiError && (error.status === 400 || error.status === 401 || error.status === 403)) {
        if (window.localStorage.getItem(REFRESH_TOKEN_KEY) !== refreshToken || getSignedInEmail() !== email) {
          throw new SessionExpiredError();
        }
        expireSession();
      }
      throw error;
    }
  };
  const operation = async () => {
    if (navigator.locks) await navigator.locks.request("transitionzero.auth.refresh", async () => { await performRefresh(); });
    else await performRefresh();
  };
  const shared = operation().finally(() => { refreshInFlight = null; });
  refreshInFlight = shared;
  return shared;
}

export async function refreshIfNeeded(): Promise<void> {
  if (refreshInFlight) return refreshInFlight;
  if (!window.localStorage.getItem(REFRESH_TOKEN_KEY)) return;
  const expiresAt = Number(window.localStorage.getItem(EXPIRES_AT_KEY));
  if (!expiresAt || !Number.isFinite(expiresAt) || expiresAt <= Date.now() + REFRESH_WINDOW_MS) {
    await refresh();
  }
}

export async function logout(): Promise<void> {
  try {
    if (window.localStorage.getItem(ACCESS_TOKEN_KEY)) {
      await request<void>("/api/auth/logout", { method: "POST" }, true);
    }
  } finally {
    clearSession();
  }
}

export function clearSession(): void {
  window.localStorage.removeItem(ACCESS_TOKEN_KEY);
  window.localStorage.removeItem(REFRESH_TOKEN_KEY);
  window.localStorage.removeItem(EXPIRES_AT_KEY);
  window.localStorage.removeItem(EMAIL_KEY);
}

export async function resendConfirmation(email: string): Promise<void> {
  await request<void>("/api/auth/resendConfirmationEmail", {
    method: "POST",
    body: JSON.stringify({ email: email.trim().toLowerCase() }),
  });
}

export async function forgotPassword(email: string): Promise<void> {
  try {
    await request<void>("/api/auth/forgotPassword", {
      method: "POST",
      body: JSON.stringify({ email: email.trim().toLowerCase() }),
    });
  } catch (error) {
    // Intentionally swallow all errors for forgot-password to maintain enumeration safety
    // The UI will show "if an account exists" message regardless
  }
}

export async function resetPassword(email: string, code: string, newPassword: string): Promise<void> {
  await request<void>("/api/auth/resetPassword", {
    method: "POST",
    body: JSON.stringify({ email: email.trim().toLowerCase(), resetCode: code, newPassword }),
  });
}

export async function confirmEmail(userId: string, code: string): Promise<void> {
  const query = new URLSearchParams({ userId, code });
  await request<void>(`/api/auth/confirmEmail?${query.toString()}`);
  window.localStorage.removeItem(PENDING_CONFIRMATION_EMAIL_KEY);
}

export async function getInfo(): Promise<AuthInfo> {
  return request<AuthInfo>("/api/auth/manage/info", {}, true);
}
