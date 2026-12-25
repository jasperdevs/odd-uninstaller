import { useState, useEffect } from "react";
import saved from "../data/releases.json";

export interface ReleaseAsset {
  name: string;
  browser_download_url: string;
  size: number;
}

export interface Release {
  id: number;
  tag_name: string;
  published_at: string;
  body: string;
  html_url: string;
  assets: ReleaseAsset[];
}

/** The releases on GitHub. It answers each visitor only so often per hour: then these are the ones saved with the website. */
export function useReleases() {
  const [releases, setReleases] = useState<Release[]>(saved);

  useEffect(() => {
    fetch("https://api.github.com/repos/jasperdevs/odd-uninstaller/releases?per_page=20", { signal: AbortSignal.timeout(4000) })
      .then((res) => res.json())
      .then((data) => { if (Array.isArray(data) && data.length) setReleases(data.filter((release) => !release.prerelease)); })
      .catch(() => {});
  }, []);

  return releases;
}
