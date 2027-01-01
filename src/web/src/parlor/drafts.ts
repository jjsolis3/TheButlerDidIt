/** Work kept on this phone until it's handed in, so a reload or a phone that fell asleep doesn't lose a drawing or an answer. */
export function savedDraft<T>(key: string, otherwise: T): T {
  try {
    return JSON.parse(sessionStorage.getItem(key) ?? 'null') ?? otherwise
  } catch {
    return otherwise
  }
}

export function saveDraft(key: string, value: unknown) {
  try {
    sessionStorage.setItem(key, JSON.stringify(value))
  } catch {
    // Full, or blocked: the page still works, it just won't survive a reload.
  }
}
