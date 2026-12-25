import { useEffect, useState, type CSSProperties, type ReactNode } from "react";
import { PlaybackButton, usePlayback } from "./Playback";
import { Swept } from "./Patterns";
import { t } from "../i18n";

const files = `${import.meta.env.BASE_URL}assets/site/demo-`;

/** The step it belongs to, how long it is shown in seconds, and what gets pressed in the end: where that is, in percent. */
type Scene = { step: 1 | 2 | 3; long: number; at: [number, number]; quiet?: boolean };
const film: Scene[] = [
  { step: 1, long: 2.2, at: [93.2, 77.4] },
  { step: 2, long: 2.8, at: [82, 56], quiet: true },
  { step: 2, long: 2.2, at: [94.4, 96.7] },
  { step: 3, long: 2.2, at: [82.4, 96.7] },
  { step: 3, long: 2.4, at: [82, 56], quiet: true },
];

/** What it is, and the app at work below, in pictures of its real window on a Mac. */
export default function HeroDemo({ children }: { children: ReactNode }) {
  const { playing, toggle } = usePlayback();
  const [now, setNow] = useState(playing ? 0 : 1);
  const [pressed, setPressed] = useState(false);
  const scene = film[now];

  useEffect(() => {
    if (!playing) return;
    const press = scene.quiet ? 0 : setTimeout(() => setPressed(true), scene.long * 1000 - 220);
    const next = setTimeout(() => { setPressed(false); setNow((now + 1) % film.length); }, scene.long * 1000);
    return () => { clearTimeout(press); clearTimeout(next); setPressed(false); };
  }, [playing, now, scene]);

  return (
    <section className="desktop">
      <div className="desktop-scene">
        <Swept />
        <div className="desktop-text on-color">{children}</div>
        <div className="desktop-screen">
          <div className="demo" role="img" aria-label={t("demo.about")}>
            {film.map((_, i) => <img key={i} className={i === now ? "shown" : undefined} src={`${files}${i + 1}.webp`} alt="" width={1880} height={1360} fetchPriority={i ? "low" : "high"} decoding="async" />)}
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
