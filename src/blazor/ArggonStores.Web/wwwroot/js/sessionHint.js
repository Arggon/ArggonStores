






export function hasCookie(name) {
  return document.cookie
    .split(';')
    .some((entry) => entry.trim().startsWith(name + '='));
}
