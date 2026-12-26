# Website (GitHub Pages)

The landing page at **https://unpaved028.github.io/ClipTyper/** is a static page in [`docs/`](docs/). No build step: GitHub Pages serves `docs/` from `master` (Settings → Pages → Deploy from a branch → `master` / `/docs`). Every push to `master` that touches `docs/` goes live within a minute or two.

Website changes are committed directly to `master`, without a pull request.

The site follows the same zero-telemetry rule as the app: no analytics, no cookies, no external fonts or scripts.

## On every release

1. `python tools/version.py published <version> SHA256SUMS.txt` with the file from the release sets the version and checksum in `docs/index.html` and the date in `docs/sitemap.xml`.
2. Enter the VirusTotal result of the new installer in `docs/index.html` ("Verifiable builds"). `python tools/version.py check` finds places that were forgotten.
3. If the release adds a notable feature or target, add it to the Features cards, the "Tested with" table or the FAQ in `docs/index.html`. If you change an FAQ answer, change it in the `FAQPage` JSON-LD block too (both must match).

Download buttons point to `releases/latest/download/...` and the version shown in the hero is read from the GitHub Releases API in the browser, so neither needs a change.

## When something changes

- **New screenshot or demo GIF:** copy it from `media/` into `docs/assets/` (the page only sees files inside `docs/`).
- **Custom domain:** add `docs/CNAME`, then replace `https://unpaved028.github.io/ClipTyper/` in `docs/index.html` (canonical, Open Graph, JSON-LD), `docs/sitemap.xml` and `docs/robots.txt`. Only then does `robots.txt` take effect, since crawlers read it at the host root.
- **Search Console / Bing:** the verification file or meta tag lives in `docs/`; keep `docs/.nojekyll` so such files are served unchanged.

## Check before pushing

- JSON-LD parses: `python3 -c "import json,re;[json.loads(m) for m in re.findall(r'<script type=\"application/ld\+json\">(.*?)</script>',open('docs/index.html').read(),re.S)]"`
- Optional: Google Rich Results Test on the live URL.
