# Cold-start failures redirect to a static waking-up page

ADR-0005 runs Web and Api at `min-replicas 0` on a serverless SQL database, so the first visitor after a quiet
spell wakes three things in turn. Web is up by the time it can answer, but its calls to Api exhaust the
resilience handler while Api and SQL are still waking, and `UseExceptionHandler("/Error")` shows the generic
error page. We turn that one case into a waiting screen that retries by itself, and leave every other failure
alone.

## Decisions

- **What counts as a cold start:** transport failures (no response), timeouts, broken circuits, and Api
  502/503/504. A 500 or any other status never does, so a real bug isn't hidden behind a game. Each Api client
  keeps the response's status code on the `HttpRequestException` it wraps, so the classifier can tell them apart.
- **Detection is a middleware that runs in every environment**, not an `IExceptionHandler`. Those only run under
  `UseExceptionHandler`, which this app registers outside Development, so local runs and E2E would never redirect.
  The middleware is the inner catch: it redirects (303) to the waking-up page when a cold-start failure escapes a
  request that hasn't started its response, and rethrows everything else to the normal error handling.
- **The page is plain HTML, JS and canvas under `wwwroot`**, not a Razor page or an interactive component. The
  services that are asleep may be the ones Blazor needs, and the redirect is a full page load, so its scripts
  always run. It reuses the `--vlg-*` tokens and the theme script.
- **`GET /ready` on Web probes Web → Api → SQL** through Api's `GET /internal/ready`, which opens a database
  connection. `/health` can't be reused: it is mapped only in Development. `/ready` is anonymous and returns only
  200 or 503 with `no-store`, and is deliberately left without a rate limit or cache. It shares the exposure of any
  public page, which also wakes the stack.
- **Once a visitor has started the game, the page never navigates on its own.** A "Camp's ready" banner offers
  Continue. `waking-up.html?play=1` opens straight into the game (not under reduced motion). The game is a separate full-screen view, started only from the "Play a game while you wait" link.

## Considered options

- **`IExceptionHandler`**: rejected, see above.
- **A Razor static-SSR page with an empty layout**: rejected; it would depend on the server rendering pipeline and
  Blazor's enhanced navigation not swallowing its scripts.
- **Rate limiting or caching `/ready`**: rejected as more machinery than the exposure warrants at this scale.

## Consequences

- Pages that catch a `*DataUnavailableException` themselves keep their inline errors (P15-4, #278), and failures
  inside a live interactive circuit still reach `#blazor-error-ui` (P15-5, #277).
- A new Api client that builds its own unexpected-status exception would quietly make its 503s look like real
  errors; clients use `ApiFailure.Unexpected(response)`, which keeps the status code.
