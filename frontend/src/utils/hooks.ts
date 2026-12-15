import { useEffect, useState } from 'react';

/**
 * Delays updating a value until it has remained unchanged for `delayMs`.
 * Prevents firing redundant API/SQL queries on every keystroke in search inputs.
 */
export function useDebouncedValue<T>(value: T, delayMs = 250): T {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delayMs);
    return () => window.clearTimeout(timer);
  }, [value, delayMs]);

  return debounced;
}
