import { t, type Key } from "../i18n";

/** Each has a picture with its id as the name. */
export type Feature = { id: string };

const group = (name: Key, ...ids: string[]) => ({ name, features: ids.map((id): Feature => ({ id })) });

export const featureGroups = [
  group("g.find", "apps", "search", "mac", "linux"),
  group("g.remove", "several", "problems"),
  group("g.clean", "leftovers", "unsure"),
  group("g.back", "done", "history"),
  group("g.yours", "settings", "commands"),
];

const all = featureGroups.flatMap((item) => item.features);
export const highlights = ["leftovers", "history", "apps", "problems", "commands"].map((id) => all.find((feature) => feature.id === id)!);

/** How long the slideshow stays on a feature, in milliseconds. */
export const SHOW_FOR = 5000;

/** A feature's title (t) or description (d). */
export const featureText = (feature: Feature, part: "t" | "d") => t(`f.${feature.id}.${part}` as Key);
