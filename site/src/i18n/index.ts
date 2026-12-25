import en from "./en.json";

export type Key = keyof typeof en;

/** Every text of the site is in en.json, so that other languages can follow like on OddSnap's site. */
export const language = "en";
const base = import.meta.env.BASE_URL;
export const start = base;

const strings: Record<string, string> = en;

export function t(key: Key, values?: Record<string, string | number>) {
  const text = strings[key];
  return values ? text.replace(/\{(\w+)\}/g, (whole, name) => String(values[name] ?? whole)) : text;
}

/** For a sentence with a link in it, written as "before [the link] after". */
export function linked(key: Key): [string, string, string] {
  const [, before, link, after] = /^(.*)\[(.*)\](.*)$/s.exec(t(key)) ?? ["", t(key), "", ""];
  return [before, link, after];
}
