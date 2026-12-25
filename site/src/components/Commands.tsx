import { useState } from "react";
import { t } from "../i18n";

// From odd-suite's site. Only commands that work in the version that can be downloaded.
const lines = ["leftovers Inkwell", "remove Inkwell 'Kiln Editor'", "undo", "list --sizes --sort size --json"];

/** Commands to copy. */
export default function Commands() {
  const [copied, setCopied] = useState(-1);
  const copy = (line: string, n: number) => navigator.clipboard.writeText(line).then(() => { setCopied(n); setTimeout(() => setCopied(-1), 1400); }, () => {});
  return (
    <div className="commands on-color">
      <ul>
        {lines.map((words, n) => {
          const line = `odduninstaller ${words}`;
          return (
            <li key={line}>
              <span>{t(`terminal.${n + 1}` as "terminal.1")}</span>
              <code tabIndex={0}>{line}</code>
              <button type="button" className="button" onClick={() => copy(line, n)} aria-label={`${t("terminal.copy")} ${line}`}><span aria-live="polite">{t(copied === n ? "terminal.copied" : "terminal.copy")}</span></button>
            </li>
          );
        })}
      </ul>
      <a href="https://github.com/jasperdevs/odd-uninstaller/blob/main/docs/COMMANDS.md" target="_blank" rel="noopener noreferrer">{t("terminal.all")}</a>
    </div>
  );
}
