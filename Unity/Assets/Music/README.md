# Music

Tracks that any section's scenes may play: three pieces, each as its mix,
its four stems and its XAS version 2 analysis. Added on 2026-12-24 for
the Visuals section, at the owner's request. Everything here is in Git LFS.

| Folder | Mix | Analysis | Length | Tempo found | Sections found | Drops found |
| --- | --- | --- | --- | --- | --- | --- |
| `Anubis` | `Anubis.mp3` | `Anubis.xas` | 181.5 s | 78 pulses/min, 59 bars | A B A B B A | 2 |
| `Kepler` | `kepler.mp3` | `kepler.xas` | 186.6 s | 140 pulses/min, 109 bars, 2 tempo regions | A B C B B B C | 2 |
| `Wrenched` | `ES_Wrenched.mp3` | `ES_Wrenched.xas` | 234.4 s | 174 pulses/min, 171 bars | A A A A B A B A B A | 5 |

Tempo, sections and drops are the pipeline's estimates. Nobody has
checked them against the music.

**Stems.** `<mix> STEMS BASS`, `DRUMS`, `INSTRUMENTS` and `MELODY`. The
pipeline finds them by these names, so keep them. In the analysis the
stems are named `bass`, `drums`, `instruments` and `melody`.

**Rights.** The files' tags name T-Shirts & Sweats, an artist of
Epidemic Sound, as the author of Anubis and Wrenched, and the note that
came with the three tracks links to that artist's page. They are not
free to pass on: check the licence before the repository, or a build
that holds them, reaches anyone else.

**How the analyses were made.** On 2026-12-24, with
`sonosthesia-audio-pipeline` 3.0.0.dev0 (branch `dev`, commit 46e8b53),
`standard` profile, the supplied stems, permissive analysers only:

```
sonosthesia-audio analyse Anubis.mp3
```

An analysis belongs to its audio. After replacing a mix or a stem, run
the pipeline again and commit both.
