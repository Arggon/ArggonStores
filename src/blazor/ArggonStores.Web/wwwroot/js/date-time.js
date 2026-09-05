// Browser timezone detection for the display timezone service (IDateTimeZoneService).
// Detected once per session and used as fallback when the store has no configured timezone.

/**
 * Returns the browser's IANA timezone identifier via the Intl API.
 * @returns {string|null} IANA timezone id (e.g. "America/Argentina/Buenos_Aires") or null when unavailable.
 */
export function getTimeZone() {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch (_) {
    return null;
  }
}
