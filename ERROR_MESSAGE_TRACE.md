# Error Message Mapping Trace

## Implementation Overview

The error mapping is implemented in `src/services/authService.ts` via the `getAuthErrorMessage()` function, which is used by all auth UI components.

### Error Mapping Logic

```typescript
function getErrorMessage(error: unknown): string {
  if (error instanceof AuthApiError) {
    if (error.status === 401) {
      return "Invalid email or password.";
    }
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
```

---

## Case Analysis

### (a) Sign-in with HTTP 401 (nonexistent account or wrong password)

**Flow:**
1. User submits sign-in form
2. `AuthForm.tsx` calls `login(email, password)` from `authService.ts`
3. `login()` calls `request<TokenResponse>()` with `/api/auth/login?useCookies=false`
4. API returns 401 (not allowed for wrong credentials, not unconfirmed)
5. `request()` reads the 401 response and throws: `new AuthApiError(detail || ..., 401, detail)`
6. `login()` checks if it's `EmailNotConfirmedError` (requires detail === "NotAllowed"), which is NOT this case
7. `login()` re-throws the `AuthApiError` with status 401
8. `AuthForm.tsx` catches the error in the submit handler and calls `getAuthErrorMessage(submitError)`
9. `getAuthErrorMessage()` sees `status === 401` and returns: **"Invalid email or password."**

**Result:** ✓ Shows "Invalid email or password."

---

### (b) Sign-in with network failure (dev API stopped)

**Flow:**
1. User submits sign-in form
2. `AuthForm.tsx` calls `login(email, password)` from `authService.ts`
3. `login()` calls `request<TokenResponse>()` with `/api/auth/login?useCookies=false`
4. Network request fails (fetch throws or no response received)
5. The thrown error is NOT an `AuthApiError`, so it propagates uncaught
6. `AuthForm.tsx` catches the error in the submit handler and calls `getAuthErrorMessage(submitError)`
7. `getAuthErrorMessage()` sees error is NOT an `AuthApiError` and returns default: **"We couldn't reach the service. Check your connection and try again."**

**Result:** ✓ Shows "We couldn't reach the service. Check your connection and try again."

---

### (c) Sign-in with HTTP 500 (server error)

**Flow:**
1. User submits sign-in form
2. `AuthForm.tsx` calls `login(email, password)` from `authService.ts`
3. `login()` calls `request<TokenResponse>()` with `/api/auth/login?useCookies=false`
4. API returns 500
5. `request()` reads the 500 response and throws: `new AuthApiError(detail || ..., 500, detail)`
6. `login()` checks if it's `EmailNotConfirmedError`, which it's NOT
7. `login()` re-throws the `AuthApiError` with status 500
8. `AuthForm.tsx` catches the error in the submit handler and calls `getAuthErrorMessage(submitError)`
9. `getAuthErrorMessage()` sees `status >= 500` and returns: **"Something went wrong on our side. Please try again in a moment."**

**Result:** ✓ Shows "Something went wrong on our side. Please try again in a moment."

---

### (d) Forgot-password for nonexistent email

**Flow:**
1. User enters email and submits forgot-password form
2. `ForgotPasswordPage.tsx` calls `forgotPassword(email)` from `authService.ts`
3. `forgotPassword()` calls `request<void>()` with `/api/auth/forgotPassword`
4. API returns 400 or 401 (email doesn't exist - but enumeration-safe, so API doesn't distinguish)
5. `request()` reads the response and throws: `new AuthApiError(detail || ..., statusCode, detail)`
6. `forgotPassword()` INTENTIONALLY catches and swallows ALL errors (including network failures and 500s)
7. No error is thrown to the caller
8. `ForgotPasswordPage.tsx` catches nothing and transitions to "sent" phase
9. User sees: **"If an account exists for [email], we've sent a reset link. It expires in 60 minutes."**

**Result:** ✓ Shows enumeration-safe message regardless of success or failure

---

## Component Usage

All components import and use `getAuthErrorMessage()`:

- **`AuthForm.tsx`**: 
  - Uses in submit handler (sign-in/sign-up)
  - Uses in `sendConfirmationAgain()` handler
  
- **`PasswordResetPage.tsx`**: 
  - Uses in `submitRequest()` handler (forgot-password request)
  - Uses in `resendLink()` handler (resend reset link)
  - Uses in `submitNewPassword()` handler (reset password with token)

---

## Success Path Preservation

No changes were made to:
- Token storage in `storeTokens()`
- Session clearing in `clearSession()`
- Routing logic in components
- Enumeration-safe success messages (e.g., forgot-password "if an account exists" message)

All behavior is identical to before except for error message text display.
