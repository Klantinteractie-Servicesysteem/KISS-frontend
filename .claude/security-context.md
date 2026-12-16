# Security context: KISS (KISS-frontend)

<!--
Read by the /ethical-hacker review (https://github.com/ICATT-Menselijk-Digitaal/ethical-hacker)
before every run. It describes how KISS is secured by design, so the review can judge how a change
relates to the rest of the codebase. Generated from the code at main c14223ab; keep it up to date
when the architecture changes.

This repository is public. Describe the design, never weaknesses: no unfixed vulnerabilities,
no secrets, no environment- or municipality-specific details. Write focus areas as design rules
("new endpoints must ..."), not as observations ("endpoint X does not ...").
-->

## Report language

nl

## System overview

KISS (Klantinteractie-Servicesysteem) is a customer-contact application for Dutch municipalities. Klantcontactmedewerkers use it to look up citizens and companies, search knowledge sources, register contactmomenten and create contactverzoeken. It consists of a Vue 3 SPA (`src/`), an ASP.NET Core backend-for-frontend (`Kiss.Bff/`) that serves the SPA and talks to all backends, its own Postgres database, and a separate `Kiss.Elastic.Sync` job that fills Elasticsearch. It runs on Kubernetes via the Helm chart in `helm/kiss-chart/`. It is normally not exposed to the internet.

Paths starting with `Config/`, `Extern/` or `Intern/` are relative to `Kiss.Bff/`.

## Trust boundaries and data flows

| From | To | How it authenticates | Notes |
|---|---|---|---|
| Browser | Kiss.Bff | Cookie session after OIDC login | SameSite=Strict, HttpOnly, Secure, 60 min sliding |
| Kiss.Bff | OpenKlant 2 (klantinteracties) | Static token per registry | `Extern/Klantinteracties/` |
| Kiss.Bff | OpenKlant 1, Contactmomenten, Zaken, Catalogi, Documenten (ZGW) | HS256 JWT generated per request with `client_id` and `user_id` | `Extern/ZgwTokenProvider.cs` |
| Kiss.Bff | Objects API (afdelingen, groepen, interne taken, VAC's, logboek) | Token or ZGW JWT | `Extern/` per resource |
| Kiss.Bff | Haal Centraal BRP, KvK | API key plus configured headers | `Extern/HaalCentraal/`, `Extern/Kvk/` |
| Kiss.Bff | Elasticsearch | Basic auth | `Extern/Elasticsearch/`, query built server-side |
| Kiss.Bff | PABC | API key | Supplies roles and zaaktype permissions |
| Kiss.Bff | Postgres | Connection string | Own data: berichten, skills, links, kanalen, contactmomentdetails, etc. |
| External system | Kiss.Bff `api/contactmomentendetails` | JWT Bearer, `ExternSysteem` policy | Management information export |

Registries (OpenKlant, zaaksystemen) can be configured multiple times (`REGISTERS__n__*`). The browser chooses one with the `systemIdentifier` header, which must match a configured registry.

## Authentication

- Configured in `Kiss.Bff/Config/AuthenticationSetup.cs`. Default scheme is a cookie; OIDC (code flow with PKCE) is the challenge scheme.
- Anonymous auth endpoints: `GET api/challenge` (login, takes a relative `returnUrl`), `GET api/logoff`, `GET api/me`.
- If PABC is configured, the identity provider's role claims are replaced at login by the roles PABC returns.
- No anti-forgery tokens: the app relies on the SameSite=Strict cookie (accepted risk, see below).

## Authorization: roles and where they are enforced

Roles: Klantcontactmedewerker (KCM), Redacteur, Beheerder, Kennisbank. Role names are configurable.

- **Fallback policy = role KCM** (`AuthenticationSetup.cs`). Every endpoint without its own authorization metadata requires KCM. This includes the custom proxy controllers and YARP routes without a permission.
- **An explicit `[Authorize(Policy = ...)]` or `[RequirePermission(...)]` replaces the fallback; it does not add to it.** A new endpoint with a looser policy than KCM is reachable by roles that otherwise cannot reach KCM functionality.
- Named policies: `KcmOrRedactie`, `Redactie`, `KcmOrKennisbank`, `KcmOrRedactieOrKennisbank`, `ExternSysteem`.
- Permissions per role: `Config/Permissions/PermissionConfiguration.cs`. YARP routes get their permission policy via `Config/ProxyConfig.cs`.
- Frontend route guards (`src/router/index.ts`) are UI only.

| Role | Can do | Enforced in |
|---|---|---|
| KCM | All customer-contact functionality, read access to beheer data | Fallback policy, permissions |
| Redacteur | Manage berichten, links, VAC's; read verwerkingslogs | Permissions, `Redactie` policy |
| Beheerder | Manage skills, gespreksresultaten, kanalen, contactformulieren | Permissions |
| Kennisbank | Search knowledge sources only, with some fields excluded | `KcmOrKennisbank`, Elastic field exclusions |

- **Only KCM is meant to see customer data.** Redacteur, Beheerder and Kennisbank are functional roles: a user with only one of these roles must not reach klantcontacten, contactverzoeken, interne taken, klanten, zaken or other register data beyond what the table above lists. Beheerder manages KISS's own configuration; it is not a system administrator.

## Data scoping

- **Access to registers is application-level by design** (`docs/decision-record/autorisatie.md`): the BFF calls OpenKlant, Objects API, etc. with its own credentials, and does not filter per user, afdeling or groep. Any KCM can see all klantcontacten, contactverzoeken and klanten. This is not a finding by itself. It applies to KCM only, not to roles without KCM.
- **Zaaktype filtering via PABC:** when `ZAAKSYSTEEM_USE_PABC` is on, users only see zaken of zaaktypes PABC allows them. The filter is implemented in `Extern/ZaakGerichtWerken/Zaaksysteem/ZaaksysteemController.cs`. Any new endpoint or proxy route that returns zaak data must apply it too.
- Read status of berichten is per user (`User.GetId()`).

## Patterns that pass requests through

These are where a new feature most easily opens a gap. Two mechanisms:

1. **YARP routes** (`Config/ProxyConfig.cs`): `/api/{route}/{**any}`, prefix stripped, `Cookie` header removed, other browser headers forwarded. Per route a transform adds credentials and sometimes forces query values.
2. **`ProxyResult` controllers** (`Config/ProxyConfig.cs`): build a new request with the BFF's credentials and copy upstream response headers back.

For most routes the browser controls the path, query string and body sent to the backend, while the BFF adds its credentials. Main routes:

| Prefix | Backend | Browser controls | Authz |
|---|---|---|---|
| `/api/klantinteracties/{**path}` | OpenKlant 2 | Method (GET/POST/PUT), path, query, body | Fallback KCM |
| `/api/klanten/{**path}`, `/api/contactmomenten/{**path}` | OpenKlant 1 / contactmomenten | Path, query, body | Fallback KCM |
| `/api/zaken/…`, `/api/catalogi/…`, `/api/documenten/…` | Zaaksysteem | GET path and query | Fallback KCM |
| `/api/afdelingen/*`, `/api/groepen/*`, `/api/vacs/*`, `/api/logboek/*`, `/api/internetaak/…` | Objects API | Varies per route; some force `type` | Permission or fallback |
| `/api/kvk/*` | KvK | Path, query | Fallback KCM |
| `/api/haalcentraal/brp/personen` | BRP | Body (query type) | Fallback KCM |
| `/api/postklantcontacten`, `/api/postcontactmomenten`, `/api/postinternetaak`, POST `…/objects` | Various | Body; some fields overwritten server-side from claims | Fallback KCM |

When reviewing a change here, check: which new backend paths become reachable, which credentials are added, whether values the BFF is supposed to force (type, medewerker identification) can be overridden by the client, and whether new response data reaches roles that should not see it.

## Sensitive data

- Citizen data from BRP (including BSN), contact details, klantcontacten and their content, contactverzoeken, zaken and documents.
- Medewerker identities (email, used as `user_id` towards backends).
- Backend credentials: registry tokens, ZGW client secrets, API keys, Elastic credentials, `MANAGEMENTINFORMATIE_API_KEY`. Stored in a Kubernetes Secret via `helm/kiss-chart/templates/secret.yaml`.

## Accepted risks

- No anti-forgery token validation; mitigated by SameSite=Strict cookies and the app not being internet-facing (`security.md`).
- Application-level authorization towards registers instead of per-user (`docs/decision-record/autorisatie.md`).
- 400 errors from zaaksystemen are deliberately not logged (`docs/decision-record/zaken.md`).

## Covered by other tools

- Dependency and container image vulnerabilities: Snyk on every PR.

## Extra focus areas

- New endpoints or YARP routes: is the policy at least as strict as the data needs, given that an explicit policy replaces the KCM fallback?
- New use of an existing catch-all proxy: which additional backend paths or methods does it now make reachable?
- Values the BFF should set from the user's claims (medewerker identification, actor) instead of trusting the client.
- Zaak data: the PABC zaaktype filter must apply to every route that returns it.
- HTML from knowledge sources or berichten rendered in the SPA (`v-html`): it must pass the sanitizer.
- Data returned to the Kennisbank role.

## Extra exclusions

- Per-user scoping of register data (see accepted risks), unless a change claims to introduce such scoping and gets it wrong.
