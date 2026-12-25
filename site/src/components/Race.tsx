import { useEffect, useRef, useState } from "react";
import speed from "../data/speed.json";
import { t } from "../i18n";

const PANES = 24;
const say = (ms: number) => (ms < 100 ? `${+ms.toPrecision(2)} ms` : `${(ms / 1000).toFixed(1)} s`);
const longest = Math.max(...speed.runs.map((run) => run.ms));
/** Nobody waits half a minute for a race. */
const quicker = Math.ceil(longest / 8000);

/** Plays the measured times against each other. From odd-suite's site. */
export default function Race() {
  const place = useRef<HTMLElement>(null);
  const [round, setRound] = useState(0);
  const [now, setNow] = useState(Infinity);

  useEffect(() => {
    if (matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    let frame = 0, start = 0;
    const step = (time: number) => {
      start ||= time;
      const real = (time - start) * quicker;
      setNow(real);
      if (real < longest) frame = requestAnimationFrame(step);
    };
    const watch = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return;
      watch.disconnect();
      frame = requestAnimationFrame(step);
    }, { threshold: 0.5 });
    watch.observe(place.current!);
    return () => { watch.disconnect(); cancelAnimationFrame(frame); };
  }, [round]);

  return (
    <figure className="race on-color" ref={place}>
      <figcaption>{t("speed.what")}</figcaption>
      <dl>
        {speed.runs.map((run, lane) => {
          const at = Math.min(now, run.ms), lit = Math.floor((at / run.ms) * PANES);
          return <div key={run.name} className={lane === 0 ? "ours" : undefined}>
            <dt>{run.name}</dt>
            <dd><span className="lane" aria-hidden="true">{Array.from({ length: PANES }, (_, i) => <i key={i} className={i < lit ? "lit" : undefined} />)}</span><b aria-label={say(run.ms)}>{say(at)}</b></dd>
          </div>;
        })}
      </dl>
      <p>{t("speed.more")}</p>
      <p>{quicker > 1 && <span className="moves-only">{t("speed.quicker", { times: quicker })} </span>}{t("speed.how")} <a href="https://github.com/jasperdevs/odd-uninstaller/blob/main/docs-internal/SPEED.md" target="_blank" rel="noopener noreferrer">{t("speed.repeat")}</a></p>
      <button type="button" className="button moves-only" disabled={now < longest} onClick={() => setRound(round + 1)}>{t("speed.again")}</button>
    </figure>
  );
}
