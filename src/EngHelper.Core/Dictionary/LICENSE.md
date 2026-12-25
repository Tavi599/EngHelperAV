# English-Ukrainian dictionary data

`en-uk.json.gz` is made from the npm package [@langle/en-uk](https://www.npmjs.com/package/@langle/en-uk) 2026.1223.0
and is licensed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), like its source.

The package is derived from:

- [English Wiktionary](https://en.wiktionary.org/), by its contributors, extracted by wiktextract and published by
  [kaikki.org](https://kaikki.org/). CC BY-SA 4.0.
- [FrequencyWords](https://github.com/hermitdave/FrequencyWords), by Hermit Dave, from the OpenSubtitles 2018 corpus.
  CC BY-SA 4.0.
- Meanings and an order of senses written by AI for [Langle](https://github.com/stkhat/langle).

Changes: the files were merged, the source marks and stress marks were removed and the result was compressed. Of the
capitalized entries only those from the translation tables of Wiktionary were kept. Other spellings and synonyms that
@langle/en-defs refers to these entries were added.

## Definitions

`definitions.json.gz` is made from the npm package [@langle/en-defs](https://www.npmjs.com/package/@langle/en-defs)
2026.1223.0 and is licensed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), like its source. The
package is derived from [English Wiktionary](https://en.wiktionary.org/), by its contributors, extracted by wiktextract
and published by [kaikki.org](https://kaikki.org/), CC BY-SA 4.0.

Changes: only the first definition of the terms without a Ukrainian translation was kept, long definitions were
shortened, names, species and vulgar terms were left out, and the definitions were translated into Ukrainian by the
[Firefox translation model](https://github.com/mozilla/translations) without a review.

## Set expressions

`expressions.txt` was written for this project by Claude (Anthropic) without copying from a dictionary. It is licensed
under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).
