import { useEffect, useState, type CSSProperties, type ReactNode } from "react";
import { systemIcons } from "./Icons";
import { PlaybackButton, usePlayback } from "./Playback";
import { HeroBursts } from "./Patterns";
import { here, systems, type System } from "../data/systems";
import { t } from "../i18n";

const files = `${import.meta.env.BASE_URL}assets/site/demo-`;

/** The step it belongs to, how long it is shown in seconds, and what gets pressed in the end: where that is, in percent. */
type Scene = { step: 1 | 2 | 3; long: number; at: [number, number]; quiet?: boolean };
const scenes = (remove: [number, number], clean: [number, number], back: [number, number]): Scene[] => [
  { step: 1, long: 2.6, at: remove },
  { step: 2, long: 3.4, at: [66, 62], quiet: true },
  { step: 2, long: 2.8, at: clean },
  { step: 3, long: 2.4, at: back },
  { step: 3, long: 2.8, at: [66, 62], quiet: true },
];
const films: Record<System, Scene[]> = {
  Windows: scenes([89.6, 83.6], [81.3, 96.2], [92, 96.2]),
  Mac: scenes([91, 79.7], [92.4, 96.2], [80.8, 96.2]),
  Linux: scenes([90.9, 77.2], [92.2, 96], [78, 96]),
};

/** What it is, and the app at work below, in pictures of its window that the tests of the app take. */
export default function HeroDemo({ children }: { children: ReactNode }) {
  const { playing, toggle } = usePlayback();
  const [system, setSystem] = useState<System>(here ?? "Windows");
  const [now, setNow] = useState(playing ? 0 : 2);
  const [pressed, setPressed] = useState(false);
  const film = films[system], scene = film[now];

  useEffect(() => {
    if (!playing) return;
    const press = scene.quiet ? 0 : setTimeout(() => setPressed(true), scene.long * 1000 - 220);
    const next = setTimeout(() => { setPressed(false); setNow((now + 1) % film.length); }, scene.long * 1000);
    return () => { clearTimeout(press); clearTimeout(next); setPressed(false); };
  }, [playing, now, film, scene]);

  return (
    <section className={`desktop ${playing ? "" : "paused"}`}>
      <div className="desktop-scene selected">
        <HeroBursts />
        <div className="desktop-text on-blue">{children}</div>
        <div className="desktop-screen">
          <div className="demo-looks" role="group" aria-label={t("demo.label")}>
            {systems.map((name) => <button key={name} type="button" aria-pressed={name === system} onClick={() => { setSystem(name); setNow(playing ? 0 : now); }}>{systemIcons[name]}{name}</button>)}
          </div>
          <div className="demo" role="img" aria-label={t("demo.about")}>
            {film.map((_, i) => {
              const file = (look: string) => `${files}${system.toLowerCase()}-${look}-${i + 1}.webp`;
              return (
                <picture key={`${system} ${i}`}>
                  <source media="(prefers-color-scheme: dark)" srcSet={file("dark")} />
                  <img className={i === now ? "shown" : undefined} src={file("light")} alt="" width={1410} height={1020} fetchPriority={i ? "low" : "high"} decoding="async" />
                </picture>
              );
            })}
            {playing && (
              <svg className={pressed ? "pointer down" : "pointer"} style={{ left: `${scene.at[0]}%`, top: `${scene.at[1]}%` } as CSSProperties} viewBox="0 0 24 32">
                <path d="M2 2v23l6-5.500 4.200 9.600 4.600-2-4.200-9.400h8.400z" fill="#14171a" stroke="#fff" strokeWidth="2" strokeLinejoin="round" />
              </svg>
            )}
            <PlaybackButton playing={playing} toggle={toggle} about={t("demo.about")} />
          </div>
        </div>
        <ol className="how-to">
          {([1, 2, 3] as const).map((step) => <li key={step} className={scene.step === step ? "now" : undefined}><b>{step}</b>{t(`demo.${step}`)}</li>)}
        </ol>
      </div>
    </section>
  );
}
