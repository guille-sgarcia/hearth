type Invoke = (command: string, args?: Record<string, unknown>) => Promise<unknown>;

function core(): Invoke {
  const invoke = (window as unknown as { __TAURI__?: { core?: { invoke?: Invoke } } }).__TAURI__?.core?.invoke;
  if (!invoke) throw new Error("Saves are kept by the desktop app");
  return invoke;
}

/** Write the save into the OS app data directory. */
export function writeSave(data: string): Promise<void> {
  return core()("write_save", { data }).then(() => undefined);
}

/** Read that save, or null when there is none. */
export function readSave(): Promise<string | null> {
  return core()("read_save").then((value) => (typeof value === "string" ? value : null));
}
