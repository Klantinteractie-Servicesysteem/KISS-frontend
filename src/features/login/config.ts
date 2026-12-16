import type { RouteRecordRaw } from "vue-router";
import RedirectPage from "./RedirectPage.vue";

export const meUrl = "/api/me";
export const loginUrl = "/api/challenge";
export const logoutUrl = "/api/logoff";
export const redirectUrl = "/redirect-to-login";
export const sessionStorageKey = "kiss_close";

/**
 * Builds the login url, including a returnUrl so the user lands on the page
 * (including its query string) they originally requested after logging in.
 */
export function buildLoginUrl(location: Pick<Location, "pathname" | "search">) {
  const returnUrl = `${location.pathname}${location.search}`;
  return `${loginUrl}?returnUrl=${encodeURIComponent(returnUrl)}`;
}

export const redirectRoute = {
  component: RedirectPage,
  path: redirectUrl,
  beforeEnter() {
    // session storage is owned per tab.
    // we use this to check if we redirected to the login provider from this page.
    // this value is read in the LoginOverlay after a successful login.
    sessionStorage.setItem(sessionStorageKey, "true");
    window.location.href = buildLoginUrl(window.location);
  },
} as RouteRecordRaw;
