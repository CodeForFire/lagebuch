# Taktische Zeichen on the Lagekarte

How the signs of the Lagekarte are made, and how to add one (#1079).

## Reference

The signs follow the BBK's *Taktische Zeichen im Bevölkerungsschutz –
Empfehlungen zur Einführung einer FwDV 102/DV 102*, May 2024,
ISBN 978-3-949117-29-9. The number each one has there is the `Reference` of its
catalogue entry.

**No BBK file may enter this repository or the app**: not the original, not
converted, not traced. The BBK's files may not be passed on under this
project's MIT licence. Every sign is drawn anew: look at the printed sign, then
write its shapes by hand. Do not extract path data from the PDF, and do not
commit a copy or a screenshot of the Empfehlungen, in a pull request's body
either.

The vehicles' own signs are something else: `TacticalSignControl` draws them
after the CC0 set [jonas-koeritz/Taktische-Zeichen](https://github.com/jonas-koeritz/Taktische-Zeichen).

## How a sign is stored

An Einsatz stores a sign's **key** and its **name**, never a reference into the
catalogue. A build that does not know a key shows a white plate with the stored
name. Adding signs therefore needs no migration and no new protocol version.
For the same reason a key, once released, is never renamed or used for another
sign.

## What is left out

The catalogue holds what marks the Lage: dangers, damage, places and measures.
Left out on purpose:

- **Units, vehicles and persons** (1.1 to 1.5 and the appendices' Einheiten and
  Einsatzmittel). The Lagekarte draws them from the Kräfte; a sign placed by
  hand could show the same vehicle twice.
- **Additions to other signs**: marks for a special role or vehicle (chapter 3),
  kinds of vehicles (5.1), strengths (5.3), sizes of units (5.4 and 5.5), times
  (5.6), levels of administration (5.7) and texts beside a sign (chapter 6). None
  of them says anything about the Lage on its own.
- **IuK** (appendix J): mostly connections between two points, which a sign at
  one spot cannot show.
- **Areas and signs that need a text**: Gebiet (1.9) and Ereignis (1.13), and
  Raum / Behälter (1.8), which says nothing on its own.
- **Symbols of chapter 4 that name no measure**: substances (4.1.6 to 4.1.8,
  4.3.2), animals (4.10.3 to 4.10.7), objects and facilities (4.6.6, 4.8.1,
  4.8.3, 4.8.9, 4.8.10, 4.8.15, 4.8.16). Those of the Versorgung (4.8.2, 4.8.5,
  4.8.6, 4.8.11 to 4.8.14) are for appendix G, and Wasserförderung (4.7.26) is
  drawn like M.13.
- **Examples of one organisation or district**, such as D.3.8 to D.4.5, and
  the places run by the Polizei (G.3.2), the Bundeswehr (G.3.5) or Spontanhelfer
  (N.2.3).
- **Bereitstellungsraum mit Meldekopf** (D.2.2), a second kind of
  Bereitstellungsraum beside the one from the Organisation. F.3.8 is that same
  Bereitstellungsraum (D.2.1) printed again.

## Adding a sign

1. Add an entry to `SignCatalogue.All`
   (`src/LageBuch.AppLogic/Services/Map/Signs/SignCatalogue.cs`), or to the
   file of its chapter, such as `GefahrenUndSchaedenSigns.cs`:
   - **Key**: our own slug, `a-z`, `0-9` and hyphens. Not the BBK number, which
     may change with the next edition.
   - **Name** and, where the name alone can be misread, a **meaning**:
     *Gesperrt* means "Für Einsatzkräfte befahrbar".
   - **Category**: a new one also needs its label in `SignCatalogue.Label`.
   - **Parts**: shapes and short texts on a grid of 256 × 256, with the spot on
     the map at its middle (128, 128). Reuse the shared outlines, such as the
     Gefahr's triangle. Give every closed shape a fill, so that the map does
     not show through.
2. Decide whether it follows a road or points somewhere, as the wind does
   (`IsRotatable`), and whether "?" and "!" may stand in front of it
   (`TakesHints`).
3. Render the sheets and hold them beside the Empfehlungen:

   ```bash
   make test PROJECT=tests/LageBuch.Acceptance.Tests FILTER=FullyQualifiedName~MapSignRenderTests
   ```

   They are `taktische-zeichen-blatt-1.png` and following in the test output's
   `screenshots` folder, each also on black (`-dunkel`), as on the night map.
   Attach the ones with new signs to the pull request.

The default favourites are `SignCatalogue.DefaultFavourites`. They apply only to
a device that has not changed its own.

## Lines and areas

Beside the signs, the Lagekarte has lines and areas that are drawn by tapping
their points: a Rettungsweg, a Riegelstellung, the Grenze of an
Einsatzabschnitt, an überschwemmtes Gebiet. They follow the colours 2.9 to 2.13
of the Empfehlungen and the examples beside them. The kinds are in
`SketchCatalogue`
(`src/LageBuch.AppLogic/Services/Map/Sketches/SketchCatalogue.cs`).

An Einsatz stores the **key**, the **name**, whether it is an area, and the
points. As with a sign, a key is never renamed once released, and a build that
does not know one draws a grey line or area with the stored name. A new kind
needs no migration and no new protocol version.

What the card of a finished one offers follows from its mark: strokes can change
sides, and dots can have arrows. *Geplant*, a name and moving its points are
offered for every kind.

To add one:

1. Add a `Line` or an `Area` to `SketchCatalogue.All`, with a **meaning** where
   the marks have to be read, such as the side a Riegelstellung's strokes point
   to.
2. Pick its mark in `SketchMark`: dots, strokes on one side, a text in the line,
   or hatching. A new mark is drawn in `SketchMarks`
   (`src/LageBuch.App.Shared/Controls/SketchMarks.cs`).
3. Render the sheets, `linien-flaechen-blatt.png` and `-nacht`, hold them
   beside the Empfehlungen and attach them to the pull request:

   ```bash
   make test PROJECT=tests/LageBuch.Acceptance.Tests FILTER=FullyQualifiedName~SketchRenderTests
   ```
