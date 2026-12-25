import { useSyncExternalStore } from "react";
import { PauseIcon, PlayIcon } from "./Icons";
import { t } from "../i18n";

// Everything on the page moves or stands still together, and it starts still for people who asked their system for less motion.
let playing = !window.matchMedia("(prefers-reduced-motion: reduce)").matches;
const listeners = new Set<() => void>();
const listen = (listener: () => void) => { listeners.add(listener); return () => listeners.delete(listener); };
const toggle = () => {
  playing = !playing;
  document.documentElement.classList.toggle("paused", !playing);
  listeners.forEach((listener) => listener());
};
export const usePlayback = () => ({ playing: useSyncExternalStore(listen, () => playing), toggle });

export function PlaybackButton({ playing, toggle, about }: { playing: boolean; toggle: () => void; about: string }) {
  const label = t(playing ? "s.pause" : "s.play");
  return (
    <button type="button" className="playback" onClick={toggle} aria-label={`${label}: ${about}`} title={label}>
      {playing ? <PauseIcon /> : <PlayIcon />}
    </button>
  );
}
