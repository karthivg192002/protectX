/**
 * Email links carry their token in the URL fragment (#token=...), which browsers never send to a server. It is read
 * once and removed from the address bar and history, so it does not stay visible or get bookmarked.
 */
export function takeFragmentToken(): string | null {
  const hash = window.location.hash.startsWith('#') ? window.location.hash.slice(1) : '';
  const token = new URLSearchParams(hash).get('token');
  if (token !== null) history.replaceState(history.state, '', window.location.pathname + window.location.search);
  return token && token.length <= 100 ? token : null;
}
