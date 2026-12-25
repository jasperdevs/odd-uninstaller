import { t, type Key } from "../i18n";
import films from "./films.json";

/** Each has a picture with its id as the name, and "ms" is how long it takes if it moves. */
export type Feature = { id: string; ms?: number };

const group = (name: Key, ...ids: string[]) => ({ name, features: ids.map((id): Feature => ({ id, ms: (films as Record<string, number>)[id] })) });

export const featureGroups = [
  group("g.find", "apps", "search", "details", "mac", "linux"),
  group("g.remove", "several", "problems"),
  group("g.clean", "leftovers", "unsure", "gone"),
  group("g.back", "done", "history"),
  group("g.yours", "settings", "commands"),
];

const all = featureGroups.flatMap((item) => item.features);
export const highlights = ["leftovers", "gone", "history", "apps", "commands"].map((id) => all.find((feature) => feature.id === id)!);

/** How long the slideshow stays on a feature that doesn't move, in milliseconds. */
export const SHOW_FOR = 5000;

/** Its picture, which stands still for those who don't want anything to move. */
export const pictureOf = ({ id, ms }: Feature, playing: boolean) => `${import.meta.env.BASE_URL}assets/site/${id}${ms && !playing ? "-still" : ""}.webp`;

/** A feature's title (t) or description (d). */
export const featureText = (feature: Feature, part: "t" | "d") => t(`f.${feature.id}.${part}` as Key);
