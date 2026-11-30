# Changelog

All notable changes to this project are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
This project is pre-1.0 — breaking changes may occur in any release; see
[Semantic Versioning](https://semver.org/spec/v2.0.0.html) for what that means
once we reach 1.0.

## [Unreleased]

Unreleased entries are not kept in this file. Each change carries its own file under
[`changelog.d/`](changelog.d/), which is assembled into a section here when a release is
cut — see [CONTRIBUTING.md](CONTRIBUTING.md). For the commits themselves, see the
[unreleased changes][Unreleased].

<!-- towncrier release notes start -->

## [0.10.0] - 2026-11-30

New incident modules and Stammdaten — the wishes that came back from the field after 0.9. A
FÜHRUNG rail entry draws the Führungsorganisation as a board after FwDV 100, with Abschnitte,
Führungsfahrzeuge and TMO/DMO Funkgruppen cross-checked between levels. A Lagekarte runs offline
on downloadable Kartenpakete, with Hydranten, taktische Zeichen after DV 102, terrain and
Fließweg, GeoJSON and Luftbild layers and weather at the Einsatzort. The Gasmessung records up to
eight gases, a new Ausgabeliste tracks Geräte handed out, FF-Agent alarm mails open as an
Einsatz, and the ETB gains a Lagemeldung, search, Abschnitte and Textbausteine. The Stammdaten
grow Objekte, Straßen, Stichwörter, Funkgruppen, Messgase and Fahrzeugkennungen. New Einsätze
are saved as `.lagebuch` files with their attachments inside. The file format has moved on, so
0.9 cannot open a file 0.10 has written, and the sync protocol is now 49 with a minimum of 49:
every device of an Einsatz has to run 0.10. On Android the package is now
`de.codeforfire.lagebuch.app` and the APK is signed with a stable key, so it installs beside an
older Lagebuch, which has to be exported from and uninstalled once.

### Added

- [#1008](https://github.com/CodeForFire/lagebuch/pull/1008) - The ETB can be searched: a field above the journal narrows it to the entries containing every word typed, in the Eintrag, Von, An or Erfasst von.
- [#1015](https://github.com/CodeForFire/lagebuch/pull/1015) - The ETB edit panel now corrects an entry's Von and An as well as its Abschnitt and Eintrag, and the Verlauf and the PDF name the Von and An an edit replaced.
- [#591](https://github.com/CodeForFire/lagebuch/pull/591) - An Aufgabe given out from an ETB entry stays linked to it, so the ETB row counts its Aufgaben ("2 Aufgaben · 1 offen") and leads to them, and the Aufgabe and the Bericht show which entry it came from.
- [#593](https://github.com/CodeForFire/lagebuch/pull/593) - Textbausteine, a new Stammdaten list whose entries are each ticked for the ETB, for Aufgaben or both, are offered by typing ::kürzel in those text fields, insert their text with Enter or a tap and select the first [...] gap so it can be typed over.
- [#727](https://github.com/CodeForFire/lagebuch/pull/727) - Einsatzdaten: the address takes a Hausnummer, PLZ and Ort next to the Straße and Ortsteil, so an Einsatz outside the home Gemeinde is located unambiguously in the workspace header and the PDF (#401).
- [#728](https://github.com/CodeForFire/lagebuch/pull/728) - Stammdaten: a new Stichwörter list is offered as suggestions in the STICHWORT field of the Einsatzdaten, and a chosen Stichwort is recorded in the Stammdaten spelling (#704).
- [#729](https://github.com/CodeForFire/lagebuch/pull/729) - Dateien: an image is pasted with Strg+V or dropped as image data, such as a screenshot or a picture copied in a browser, and is added as a PNG named after the moment it arrived, while a dropped browser link now explains how to paste the picture instead of being silently ignored (#421).
- [#731](https://github.com/CodeForFire/lagebuch/pull/731) - Beteiligte: a Beteiligte/r records the Wohnung of the CO-Messung they were found in, picked on their card and listed in that Wohnung's editor, the PDF prints it in the Beteiligte table and names them under each affected Wohnung of the CO-Messprotokoll, and the location still reads once the Wohnung is gone (#702).
- [#732](https://github.com/CodeForFire/lagebuch/pull/732) - Beteiligte: a Beteiligte/r records their Aufenthaltsort after an evacuation, such as at a neighbour's or in an RTW with its Funkrufname, with the time it was last changed, on their card and in the PDF (#701).
- [#735](https://github.com/CodeForFire/lagebuch/pull/735) - Einsatzdaten: STRASSE and ORTSTEIL suggest the Straßen and Ortsteile from two new Stammdaten lists, a picked street fills in its Ortsteil, PLZ and Ort where they are still empty, and `make osm-streets` builds both lists for a Gemeinde from OpenStreetMap (#461).
- [#736](https://github.com/CodeForFire/lagebuch/pull/736) - Abschnitte, Bereitstellung and partner Einsatzleitungen can be recorded with their Auftrag and Funkgruppe, units and Funktionen placed in them, and the Führungsstufe set; the Stammdaten gain Funkgruppen, and the Bericht's Kräfte table names each unit's Abschnitt.
- [#737](https://github.com/CodeForFire/lagebuch/pull/737) - A new FÜHRUNG rail entry, where Funktionen was, draws the Führungsorganisation as an org chart with lines, like the familiar A3 sheet — Einsatzleitung, partner Einsatzleitungen, Fachberater, Bereitstellung and Abschnitte with their EL, EAL, Melder, units and summed Stärke, which can be dragged between Abschnitte or placed from a picker that Kräfte now offers too, while an Abschnitt itself can be reordered, moved under another or made one of its own by dragging its card or from its dialog — and takes Funktionen and Kräfte in as its tabs, so the rail is two entries shorter, a saved Stammdaten Navigation list is folded to match, and the Bericht prints who reports to whom (#703).
- [#741](https://github.com/CodeForFire/lagebuch/pull/741) - Stammdaten: a Fahrzeug can carry a phone number, and every vehicle that has one is listed in the Kontakte tab to search and dial, while the Fahrzeuge editor gains a stacked form on a phone like the Personal one.
- [#743](https://github.com/CodeForFire/lagebuch/pull/743) - The ETB gains a LAGEMELDUNG tab (Strg+L, or from the Rückmeldung row) that drafts the periodic situation report to the ILS with Meldender and Einsatzstelle prefilled, composes it into one Funkspruch, and on sending writes it to the ETB marked "LM n", restarts the Rückmeldung timer and lists it in the PDF Bericht, with a Buchstabier-Helfer (traditional, DIN 5009:2022 and NATO) beside it and in the journal (#592).
- [#746](https://github.com/CodeForFire/lagebuch/pull/746) - Something small for quiet minutes in the ELW now hides behind the logo in the Über dialog.
- [#749](https://github.com/CodeForFire/lagebuch/pull/749) - Objekte, a new Stammdaten list of buildings with their address, Geschosse, Wohnungen per Geschoss, Untergeschosse and Wohnungsbezeichnungen, are offered when a Haus is added to the CO-Messprotokoll, and picking one fills the dialog and creates the Haus with its labels, copied into the Einsatz so a later change to the Objekt leaves it untouched (#420).
- [#750](https://github.com/CodeForFire/lagebuch/pull/750) - Atemschutz: a Druckabfrage can record where the Trupp is, typed beside the Druck and kept with each reading, so the last Ort shows on the Trupp, the ETB line carries it, and the PDF's Messreihe lists the Trupp's route.
- [#751](https://github.com/CodeForFire/lagebuch/pull/751) - The Stammdaten take an Einsatznummer format picked from known ones, Bayern's `{A} 1.2 {JJMMTT} {NNNN}` first, or typed and flagged in the editor when it cannot be read, and the Einsatzdaten dialog of an incident without a number opens with the Einsatzart letter taken from the Stichwort and the date filled in, the caret on the gap for the Leitstelle's running number, and a non-blocking hint when a number does not match (#462).
- [#757](https://github.com/CodeForFire/lagebuch/pull/757) - Ausgabeliste: a new AUSGABE tab records each Gerät handed out, picked from a Geräte list in the Stammdaten that also says how many of each there are and asks before more are handed out than exist, with the name, phone number and organisation of the person who received it, takes it back with one ZURÜCK click, lists what is still out first, warns on Einsatz abschließen while anything has not come back, and prints the list in the PDF Bericht.
- [#768](https://github.com/CodeForFire/lagebuch/pull/768) - A Fahrzeug in the Stammdaten can carry an E-Mail address, and the Kontakte tab lists that vehicle with a button to write to it.
- [#771](https://github.com/CodeForFire/lagebuch/pull/771) - CO-Messung: a Wohnung whose key was handed over records the Schlüsselnummer on its tag, shown on the tile, in the editor and in the PDF, so the crew knows which key goes back where; joined devices must update to the same build to keep syncing.
- [#791](https://github.com/CodeForFire/lagebuch/pull/791) - Gasmessung: the former CO-Messung records up to eight gases per Wohnung, each with its own unit and bands taken from a new Messgase list in the Stammdaten and copied into the Einsatz, so CO₂, H₂S, CH₄ and a falling O₂ reach the matrix, the ETB and the PDF, the tile shows the worst gas, a Stammdaten without Messgase measures CO at the DGUV alarm thresholds 20 / 60 / 200 ppm while an Einsatz from before keeps its 30 / 200 / 800 (#410).
- [#798](https://github.com/CodeForFire/lagebuch/pull/798) - Führung gains a KARTE tab: the Lagebuchführer downloads offline Kartenpakete per Landkreis from Stammdaten → Karten and sees them as one map, marks the Einsatzort by tapping the map or by searching an address offline, places and drags units on it, sees Hydranten, Saugstellen, Löschwasserbehälter and Löschteiche from OpenStreetMap close up and taps one for its details, and every joined device sees the same Lagekarte.
- [#804](https://github.com/CodeForFire/lagebuch/pull/804) - The Lagekarte draws a Kartenpaket from its vector tiles (`map.pmtiles`), with sharp streets and whole, non-overlapping place and street names down to the closest zoom (CodeForFire/lagebuch-geodata#5).
- [#806](https://github.com/CodeForFire/lagebuch/pull/806) - The Windows installer adds a desktop shortcut, offers to start Lagebuch when it finishes so it can be pinned to the taskbar, and gives Lagebuch one AppUserModelID so a pin and the Start menu entry stay one app.
- [#807](https://github.com/CodeForFire/lagebuch/pull/807) - The Lagekarte can be turned by twisting two fingers, Shift+wheel or Shift+arrow keys, with marks and names staying upright and a compass button that turns it back to north up.
- [#812](https://github.com/CodeForFire/lagebuch/pull/812) - The FÜHRUNG board calls the FüAss Führungsunterstützung and can correct or hand over each one in place, and FUNKTIONEN gains BEARBEITEN to fix a holder's name, Funkrufname, Handynummer or typed Abschnitt without a handover.
- [#817](https://github.com/CodeForFire/lagebuch/pull/817) - Saving an address in the Einsatzdaten now marks the Einsatzort on the Karte and zooms there when the Kartenpaket knows exactly that address, and otherwise leaves the matching addresses in the KARTE search to pick from.
- [#819](https://github.com/CodeForFire/lagebuch/pull/819) - From zoom 15 the Lagekarte names Feuerwachen, Krankenhäuser, Polizei, Schulen, Kitas, Pflegeheime, Rathäuser, Apotheken and Tankstellen beside a dot coloured by kind, names rivers and lakes, and from zoom 16 marks one-way streets with arrows.
- [#820](https://github.com/CodeForFire/lagebuch/pull/820) - The Lagebuchführer can hide rail entries for one Einsatz, bring them back, and add Checklisten created in the Stammdaten after the Einsatz began.
- [#821](https://github.com/CodeForFire/lagebuch/pull/821) - Units on the Lagekarte are drawn as taktische Zeichen after DV 102, showing the Fahrzeugtyp from the Stammdaten with the Funkrufname and Stärke beside them; a pin marks exactly where each vehicle stands, and the sign can be dragged aside without moving the vehicle, tied back to its pin by a Verbindungsstrich.
- [#841](https://github.com/CodeForFire/lagebuch/pull/841) - Our own Einsatzleitung and every partner Einsatzleitung on the Führungstafel now take up to three TMO and three DMO Funkgruppen, each suggested from the Stammdaten of its kind, and show them on the card, in the ETB and in the Bericht (#828).
- [#844](https://github.com/CodeForFire/lagebuch/pull/844) - The Ausgabeliste's AUSGEGEBEN AN field suggests the Einsatz's Beteiligte and everyone in Kontakte as you type, filling in their phone number when TELEFON is still empty, while any other name can still be typed in freely (#837).
- [#845](https://github.com/CodeForFire/lagebuch/pull/845) - The Beteiligte tab gains a search field that filters the list by name, phone number, Notiz, Aufenthaltsort or Wohnung as you type, and each entry now puts two fields to a line so nearly twice as many Beteiligte fit on screen (#831).
- [#847](https://github.com/CodeForFire/lagebuch/pull/847) - Every Führungsstelle — the Einsatzleitung, each Abschnitt, Unterabschnitt, Bereitstellung and partner Einsatzleitung — can be given a Führungsfahrzeug, suggested from the Einsatz's Kräfte and the Stammdaten vehicles and shown on the Führungstafel, in the ETB and in the Bericht (#829).
- [#852](https://github.com/CodeForFire/lagebuch/pull/852) - Funkgruppen can be marked as favourites in the Stammdaten, and every Funkgruppen picker lists the favourites first and the rest alphabetically (#833).
- [#861](https://github.com/CodeForFire/lagebuch/pull/861) - In the Atemschutzüberwachung, a Trupp's Trupp-Art can be changed from its row, so a Sicherheitstrupp that goes in next keeps its crew and Druckwerte; a Trupp still bereitgestellt takes over the new Trupp-Art's Einsatzzeit, a Trupp under air keeps its running clock, and the change is written to the ETB (#835).
- [#862](https://github.com/CodeForFire/lagebuch/pull/862) - A Funktion can be ended without a handover: BEENDEN in FUNKTIONEN and FUNKTION BEENDEN in the Führung board's edit dialog ask first, then set Bis and log it in the ETB (#823).
- [#879](https://github.com/CodeForFire/lagebuch/pull/879) - Every Abschnitt, Unterabschnitt and Bereitstellung now carries up to three TMO and three DMO Funkgruppen like an Einsatzleitung, and the Führung board marks each one as shared or not with the level above and warns on the card when a kind has none in common (#878).
- [#890](https://github.com/CodeForFire/lagebuch/pull/890) - On the Führung board a Fahrzeug can be dragged onto the Einsatzleitung to make it the Führungsfahrzeug, as an alternative to the dialog; the Fahrzeug keeps its Abschnitt and status (#888).
- [#895](https://github.com/CodeForFire/lagebuch/pull/895) - Hovering a TMO or DMO Funkgruppe on the FÜHRUNG board lights up, in violet, the same Funkgruppe on every other card that has it.
- [#900](https://github.com/CodeForFire/lagebuch/pull/900) - Moving a unit, an Abschnitt or the Führungsfahrzeug on the Führung board can now be undone for a few seconds with RÜCKGÄNGIG or Ctrl+Z, which also puts back the status a unit had, and the Einsatzleitung says "WIRD FÜHRUNGSFAHRZEUG" while a unit is held over it.
- [#902](https://github.com/CodeForFire/lagebuch/pull/902) - While a unit or an Abschnitt is dragged on the Führung board, it is dimmed where it came from, and a place that refuses it says why at the foot of the board, for example "Erst die Unterabschnitte verschieben." instead of only a no-drop cursor.
- [#904](https://github.com/CodeForFire/lagebuch/pull/904) - The Lagekarte's new GELÄNDE picker lays the Kartenpaket's DGM5 heights over the map: as Schummerung, Höhenlinien, Höhenschichten, Hangneigung, or as the height above or below the Einsatzort.
- [#905](https://github.com/CodeForFire/lagebuch/pull/905) - The Lagekarte has a Nachtkarte button that draws the map, its key and the Hydranten labels in dark colours with amber main roads for a dark ELW, and the device remembers it for the next Einsatz.
- [#906](https://github.com/CodeForFire/lagebuch/pull/906) - The Lagekarte imports GeoJSON files, or a zip of them such as a DWD Ausbreitungsprognose, as Ebenen that are kept and synced with the Einsatz, recorded in the ETB and switched on and off beside the map, with the newest shown and the older ones kept on record.
- [#907](https://github.com/CodeForFire/lagebuch/pull/907) - A DWD Ausbreitungsprognose on the Lagekarte is named for its first forecast time, leaves out the empty frame of the computed area, explains its colours by substance and threshold, and gets a Zeitleiste to step through its forecast times.
- [#908](https://github.com/CodeForFire/lagebuch/pull/908) - The Lagekarte's GELÄNDE picker now shows the Fließweg from the Einsatzort: where Löschwasser or a spilled Gefahrstoff runs downhill on the DGM5, how far and how steeply, and whether it collects in a Senke or reaches a Gewässer, which the key names.
- [#911](https://github.com/CodeForFire/lagebuch/pull/911) - On request, the Lagekarte loads the wind, temperature and DWD warnings at the Einsatzort from Bright Sky, draws the wind as an arrow pointing downwind, and writes the reading into the ETB with one tap.
- [#916](https://github.com/CodeForFire/lagebuch/pull/916) - Atemschutz action buttons explain each Trupp transition, with distinct pressure hints during Einsatz and Rückzug. (#346)
- [#917](https://github.com/CodeForFire/lagebuch/pull/917) - The Dateien tab explains when no files are attached while keeping drag-and-drop available. (#347)
- [#919](https://github.com/CodeForFire/lagebuch/pull/919) - A Wasserentnahmestelle's card on the Lagekarte opens a Höhenprofil to the Einsatzort: the ground along the straight line, how much higher the Einsatzort lies, the climb on the way and any crest to pump over.
- [#933](https://github.com/CodeForFire/lagebuch/pull/933) - The Führung board records the channel the ELW uses to reach the ILS and shows which Einsatzleitung holds the Lageführung, and the Bericht prints both (#926).
- [#938](https://github.com/CodeForFire/lagebuch/pull/938) - Alarmierung: the desktop app watches a folder for FF-Agent alarm mails (saved .eml, HTML body or XML) and offers each new alarm, or one opened by hand, on the Home screen as an Einsatz, opened with its Einsatznummer, Stichwort, address, Einsatzort on the Lagekarte, a first ETB entry and the ticked Einsatzmittel as Kräfte.
- [#940](https://github.com/CodeForFire/lagebuch/pull/940) - Alarmierung: a new Stammdaten section lists the places the Funkrufnamen abbreviate ("Fürstenfeldbruck" → "FFB"), so an alarmed "Florian Fürstenfeldbruck 2/40/1" now finds and pre-ticks the vehicle "FFB 2/40/1".
- [#947](https://github.com/CodeForFire/lagebuch/pull/947) - A falling Messgas such as O2 can now carry an optional „Anreicherung ab“ limit in the Stammdaten, so an enriched reading, e.g. from 23 Vol-%, counts as Gefährlich on the tile and in the PDF, whether it comes from a multi-gas meter or a detector tube (#927).
- [#948](https://github.com/CodeForFire/lagebuch/pull/948) - A new Stammdaten list of Fahrzeugkennungen fills an empty Fahrzeugtyp from the middle number of a Funkrufname (the 12 in "FFB 1/12/1") in the editor, the Kräfte form and the alarm import, the Fahrzeugtyp pickers list the MZF and sort alphabetically, and the Kräfte Fahrzeug picker reads by Wache and Funkrufname with numbers in order.
- [#983](https://github.com/CodeForFire/lagebuch/pull/983) - The Buchstabier-Helfer has a button inside its word field that clears the word and its spelling in one click (#963).
- [#985](https://github.com/CodeForFire/lagebuch/pull/985) - The Lagemeldung fields Lage, Maßnahmen, Einheiten and Nachforderungen now offer the ETB's Textbausteine on "::", and the expanded text goes into the Funkspruch (#962).
- [#988](https://github.com/CodeForFire/lagebuch/pull/988) - An Aufgabe being edited takes the minutes until its reminder directly, shorter or longer than before and also on an Aufgabe without a timer, next to the "+5 MIN" button (#964).
- [#991](https://github.com/CodeForFire/lagebuch/pull/991) - A Bereitstellungsraum from the Organisation can be placed on the Lagekarte with its own sign, shows the name recorded there, follows every edit made there and opens its details from the map (#966).
- [#992](https://github.com/CodeForFire/lagebuch/pull/992) - ETB entries can be filed under an Einsatzabschnitt from the entry line or the edit panel, carry the Abschnitt as a badge in the grid and in the PDF, and a quick filter above the table shows one Abschnitt at a time (#971).
- [#993](https://github.com/CodeForFire/lagebuch/pull/993) - LUFTBILD LADEN on the Lagekarte downloads the visible section's Luftbild and Flurstücksgrenzen from the Bayerische Vermessungsverwaltung (BayernAtlas data, CC BY 4.0) and keeps them in the Einsatz as two Kartenebenen that sync and work offline.
- [#996](https://github.com/CodeForFire/lagebuch/pull/996) - A Trupp-Typ can be set to "Funkrufname aus Nummer" in the Stammdaten, so the Atemschutz form asks for a number instead of a Funkrufname and the Trupp is called "CSA-Trupp 1" rather than "1 · CSA-Trupp" (#995).

### Changed

- [#1004](https://github.com/CodeForFire/lagebuch/pull/1004) - StyleCop.Analyzers moves from the 1.2 beta to its first stable release, 1.3.180, with the code brought in line with its new findings and the few rules that contradict the codebase's deliberate record and ternary-chain layout turned off.
- [#1006](https://github.com/CodeForFire/lagebuch/pull/1006) - The Android app now uses the package name `de.codeforfire.lagebuch.app`, so it installs as a new app beside an older Lagebuch from a GitHub APK or the Play test and starts empty: Einsatzdateien and Stammdaten have to be exported from the old app and imported again before it is uninstalled, Kartenpakete are downloaded again in the Stammdaten editor, and joined hosts are pinned again on first connection.
- [#739](https://github.com/CodeForFire/lagebuch/pull/739) - Clicking anywhere on a Checkliste item now ticks it, not just the small checkbox.
- [#740](https://github.com/CodeForFire/lagebuch/pull/740) - New Einsätze are saved as `.lagebuch` files, which the Windows, Linux and macOS installers register with their own document icon so a double-click opens them in Lagebuch; existing `.fwincident` files keep opening the same way.
- [#745](https://github.com/CodeForFire/lagebuch/pull/745) - NEUER EINSATZ now asks before closing the loaded Einsatz, read-only ones included, and takes it off the screen before the new Einsatz starts, so cancelling no longer leaves the old one showing.
- [#758](https://github.com/CodeForFire/lagebuch/pull/758) - Attachments are now stored inside the Einsatzdatei instead of a sibling `.files` folder, an older file's folder is imported when the file is opened, and a removed attachment is wiped from the file.
- [#769](https://github.com/CodeForFire/lagebuch/pull/769) - Atemschutz names a Trupp by its Funkrufname and Trupp-Art instead of a running number, suggests only the Funkrufnamen of the Kräfte entered for the Einsatz, writes "Si." out as Sicherheitstrupp on screen and in the Bericht, and gives the Trupp column more room.
- [#782](https://github.com/CodeForFire/lagebuch/pull/782) - The suggested PDF file name now starts with `Einsatz-`, e.g. `Einsatz-20260622-0900.pdf`.
- [#785](https://github.com/CodeForFire/lagebuch/pull/785) - The address a sharing device shows to join it is now always its LAN address rather than a Tailscale address when one is up, since the command vehicle's own network is the tested setup and a VPN such as Tailscale is documented only as an untested option.
- [#810](https://github.com/CodeForFire/lagebuch/pull/810) - Contributors can run the pull request's CodeQL analysis locally with `make codeql`, the build now fails on three more of the findings CodeQL kept raising, and results in generated code no longer open alerts.
- [#811](https://github.com/CodeForFire/lagebuch/pull/811) - Kartenpakete carry the map as vector tiles only, so a Landkreis downloads at about a quarter of its former size (CodeForFire/lagebuch-geodata#4).
- [#842](https://github.com/CodeForFire/lagebuch/pull/842) - The Ausgabeliste shows one line per Gerät on a wide window, so far more entries fit without scrolling; the phone keeps its cards (#839).
- [#846](https://github.com/CodeForFire/lagebuch/pull/846) - The Geräte in the Stammdaten are listed alphabetically, and a new or renamed Gerät moves into place when the Stammdaten are saved (#830).
- [#851](https://github.com/CodeForFire/lagebuch/pull/851) - Stammdaten → Rollen now heads its slot column "Führungs-Organisation" and calls the post "Führungsunterstützung", the name the FÜHRUNG board already uses (#849).
- [#857](https://github.com/CodeForFire/lagebuch/pull/857) - Placing a Fahrzeug in a Bereitstellungsraum sets its Kräfte status to Bereitstellungsraum, and placing it in an Abschnitt sets it to Im Einsatz, whether it is placed in Organisation or from the Kräfte list (#827).
- [#867](https://github.com/CodeForFire/lagebuch/pull/867) - A Lagemeldung is now read out and written to the ETB as "3. Lagemeldung von Buchenauerstraße 12 · …", and its Einsatzstelle is prefilled and suggested as street and house number only, without Ortsteil, PLZ or Ort.
- [#868](https://github.com/CodeForFire/lagebuch/pull/868) - A release tag now uploads the Android App Bundle to Google Play as a draft, and the release APK is signed with the stable upload key instead of a fresh debug key, so a sideloaded install updates in place from this release on (the previous debug-signed APK has to be uninstalled once).
- [#876](https://github.com/CodeForFire/lagebuch/pull/876) - The Stammdaten call a Funkgruppe's number its Kurzwahl and its Art its Betriebsart, Funkgruppen pickers list a group as "307_F (KW: 307)", and each suggestion shows the group's Notiz underneath so the Lagebuchführer can see what it is for.
- [#891](https://github.com/CodeForFire/lagebuch/pull/891) - The Führung tab KARTE is now called LAGEKARTE, and the Einsatzstelle is marked by a pin with "ESt" in its head and its tip on the spot instead of a round "E", with taktische Zeichen placed clear of it (#885).
- [#894](https://github.com/CodeForFire/lagebuch/pull/894) - The Lagekarte zooms two levels closer, down to a single building, so taktische Zeichen can be placed precisely.
- [#896](https://github.com/CodeForFire/lagebuch/pull/896) - A unit on the Führung board no longer repeats its Wache under its Funkrufname, which already names it.
- [#898](https://github.com/CodeForFire/lagebuch/pull/898) - On the Führung board, a unit's Abschnitt picker is now an icon at the end of its Stärke line instead of a line of its own repeating the card's name.
- [#899](https://github.com/CodeForFire/lagebuch/pull/899) - A unit's Fahrzeugtyp, the taktisches Zeichen on the Lagekarte, is now set in the Kräfte tab, in the list and when the unit is added, and the Lagekarte side panel only shows the Lage (#886).
- [#903](https://github.com/CodeForFire/lagebuch/pull/903) - On the Führung board a card that would land before another now shows a bar down that card's left edge instead of a line above its head, the cards no longer jump when a card drag starts because the drop strips take the place of the button rows, and the grips are larger with a tooltip that names the other way to move a unit or an Abschnitt.
- [#909](https://github.com/CodeForFire/lagebuch/pull/909) - On the Lagekarte every Löschwasser-Entnahmestelle is now a flag standing on its exact spot, its glyph saying what it is (Unterflur-, Überflur- or Wandhydrant, Saugstelle, Brunnen, Zisterne, Löschteich) and its colour where the water comes from: red for a hydrant on the Trinkwassernetz, blue for a source independent of it. The flag says the DN, or a Löschwasserbehälter's volume, and close up also the Lage, the outlets by Storz size ("A, 2×B") and whether it stands on private ground; further out it shrinks to a dot in the same colour. Its card adds the outlets, the access and when a mapper last checked it on site.
- [#910](https://github.com/CodeForFire/lagebuch/pull/910) - The unit list beside the Lagekarte no longer repeats the Feuerwehr under every Funkrufname and shows only the unit's status there.
- [#913](https://github.com/CodeForFire/lagebuch/pull/913) - Taktische Zeichen on the Lagekarte now draw the mark of their Fahrzeugtyp after DV 102, so a Löschfahrzeug shows its fork, a DLK its ladder, a RW its winch, a WLF its frame and an RTW, KTW or NEF its cross, also for a Fahrzeugtyp written out further such as "HLF 20" or "DLK 23/12".
- [#920](https://github.com/CodeForFire/lagebuch/pull/920) - Karten has its own place in the Stammdaten rail under "Auf diesem Gerät", and its Kartenpakete are one list that loads by itself, shows each pack as installed, updatable or new, and draws a download's progress in that pack's own row with a way to cancel it.
- [#922](https://github.com/CodeForFire/lagebuch/pull/922) - The Lagekarte draws only the taktisches Zeichen and the Funkrufname for each unit, while the EINHEITEN list beside it shows every unit compactly with its Fahrzeugtyp, Stärke and Status and icon actions, and the Ebenen move to the foot of the panel, folded away until opened or a new one arrives.
- [#949](https://github.com/CodeForFire/lagebuch/pull/949) - The Android app moves from Avalonia.Android 12.1.1 to 12.1.5.
- [#981](https://github.com/CodeForFire/lagebuch/pull/981) - Führung now orders its tabs Kräfte, Funktionen, Organisation, Lagekarte, the order an Einsatz works through them, and opens on Kräfte (#970).
- [#982](https://github.com/CodeForFire/lagebuch/pull/982) - The Android app moves from Avalonia.Android 12.1.5 to 12.1.6, the version the desktop app already uses.
- [#989](https://github.com/CodeForFire/lagebuch/pull/989) - The ETB hides Gasmessung lines behind a new "Messwerte ausblenden" checkbox, ticked by default, and the PDF report prints every measured value with its time and location in a Messungen section instead of the ETB section; Kartenebene lines now count as Systemmeldungen (#972).

### Removed

- [#813](https://github.com/CodeForFire/lagebuch/pull/813) - A Kartenpaket that still carries the old raster map (`map.mbtiles`) is no longer installed, now that every published pack has been rebuilt with vector tiles only (CodeForFire/lagebuch-geodata#33).
- [#893](https://github.com/CodeForFire/lagebuch/pull/893) - The Führungsstufe is gone from the Führung board, its Vorschlag and the Bericht, because it carried no operational meaning; files that recorded one still open, and the ETB keeps the entries saying when it was set.
- [#918](https://github.com/CodeForFire/lagebuch/pull/918) - Remove an unused status-to-foreground converter. (#342)

### Fixed

- [#1024](https://github.com/CodeForFire/lagebuch/pull/1024) - Building the full solution no longer compiles App.Shared, AppLogic, Domain, Sync and Persistence a second time from the Android head's per-ABI step, which on Linux could delete the App.Shared reference assembly while a test project was compiling against it.
- [#744](https://github.com/CodeForFire/lagebuch/pull/744) - The Einsatzdaten dialog can always be left: in its "ÄNDERUNGEN VERWERFEN?" question ABBRECHEN now discards and closes, as does a second Esc, and the way back to the form says ZURÜCK, where a second ABBRECHEN used to lead back into the form and round in a loop.
- [#747](https://github.com/CodeForFire/lagebuch/pull/747) - Opening or listing a closed Einsatz no longer leaves an empty `-wal` and `-shm` file beside the `.lagebuch` for good, which also stopped the test suite from piling tens of thousands of them into the temp folder.
- [#748](https://github.com/CodeForFire/lagebuch/pull/748) - Sync: a joined device runs its Atemschutz and Aufgaben countdowns on the host's clock instead of its own, so a device whose clock is off no longer shows a Trupp time it does not have or sounds the Rückzugsalarm late, and its footer says how far the device clock is off once that exceeds half a minute.
- [#756](https://github.com/CodeForFire/lagebuch/pull/756) - The sync protocol version now rises to 18 for the host time on `/revision`, which a merge had left counted under an older number.
- [#764](https://github.com/CodeForFire/lagebuch/pull/764) - A joined device now shows a banner when an entry was sent while the connection to the host broke or went silent, instead of losing it without a word.
- [#767](https://github.com/CodeForFire/lagebuch/pull/767) - A joined device now sends its changes to the host one after the other, so correcting an entry right after typing it no longer fails with „Eintrag nicht gefunden".
- [#770](https://github.com/CodeForFire/lagebuch/pull/770) - The Lagemeldung tab and its Buchstabier-Tafel no longer paint their hints, report details and spelling words in a near-invisible muted grey.
- [#772](https://github.com/CodeForFire/lagebuch/pull/772) - The Lagemeldung's Einsatzstelle field no longer draws its suggestion arrow on top of the ABC button beside it.
- [#773](https://github.com/CodeForFire/lagebuch/pull/773) - Pressing Tab out of an edited Lagemeldung field now moves to the next control instead of dropping the focus, which also stops the app from crashing the next time Tab reached that control.
- [#778](https://github.com/CodeForFire/lagebuch/pull/778) - A joined device whose link to the host has gone silent now returns to Home within a few seconds of leaving the Einsatz, where it used to sit on the workspace for two minutes waiting for the host to acknowledge the disconnect.
- [#779](https://github.com/CodeForFire/lagebuch/pull/779) - The Kräfte list is sorted by Funkrufname, an emptied Stärke field no longer turns red, the Stärke korrigieren buttons line up down the list, and ÜBERNEHMEN or Enter closes the editor after applying the correction.
- [#783](https://github.com/CodeForFire/lagebuch/pull/783) - The Windows, Linux and macOS installers now ship the MIT licence and the SIL Open Font License text for the bundled fonts next to the program.
- [#786](https://github.com/CodeForFire/lagebuch/pull/786) - A joining device now opens its push channel over Server-Sent Events straight away, instead of first failing a WebSocket handshake on the host's certificate and negotiating a second time on every connect and reconnect (#781).
- [#792](https://github.com/CodeForFire/lagebuch/pull/792) - When a joined device removes an attachment and its bytes cannot be wiped from the Einsatzdatei, the host's Dateien tab now says so, as it already did for a removal made on the host (#762).
- [#800](https://github.com/CodeForFire/lagebuch/pull/800) - Linux: software centres such as GNOME Software now show the installed `.deb` as MIT-licensed, with a description, screenshots and an age rating, instead of an unknown and possibly proprietary licence (#799).
- [#803](https://github.com/CodeForFire/lagebuch/pull/803) - The Linux .deb now installs on Debian testing and current Ubuntu, which ship only libicu78 (#801).
- [#805](https://github.com/CodeForFire/lagebuch/pull/805) - The About dialog shows the full version, so a pull request build names its PR number and commit and a beta its pre-release tag.
- [#808](https://github.com/CodeForFire/lagebuch/pull/808) - Lagebuch starts again on a Stammdaten database created before the Straßen list was first removed, instead of crashing with "no such column: postal_code": the leftover streets table is now widened with an empty PLZ and Ort.
- [#809](https://github.com/CodeForFire/lagebuch/pull/809) - A start that fails before the main window opens now shows a window naming the error and the folder its crash report went to, instead of closing without a word on every start while the report it left was never announced.
- [#814](https://github.com/CodeForFire/lagebuch/pull/814) - The NATO table of the Buchstabier-Helfer now says 3 and 5 the way radio does, "Tree" and "Fife", to match the "Niner" it already used for 9.
- [#815](https://github.com/CodeForFire/lagebuch/pull/815) - On the Lagekarte, a street or place name no longer runs underneath a Hydrant's label; the name gives way and is shown further along.
- [#816](https://github.com/CodeForFire/lagebuch/pull/816) - The Lagekarte address search finds a street by any word of its name, so "Druden" finds Am Drudenbogen and "Stifter" finds Adalbert-Stifter-Straße, with streets that start with the query listed first.
- [#843](https://github.com/CodeForFire/lagebuch/pull/843) - The Ausgabeliste no longer suggests a Gerät whose every unit counted in the Stammdaten is ausgegeben, and offers it again once one is returned (#838).
- [#848](https://github.com/CodeForFire/lagebuch/pull/848) - Strg+C on the ETB, Aufgaben, Funktionen, Kräfte and Atemschutz grids copies the clicked cell instead of the whole row in quotes, a right-click on a cell offers „Kopieren“ and „Zeile kopieren“, and Aufgaben and Atemschutz rows no longer copy as empty quotes (#836).
- [#850](https://github.com/CodeForFire/lagebuch/pull/850) - Fields in an abgeschlossen Einsatz and in a sent Lagemeldung are read-only instead of disabled, so their text can be selected and copied in Beteiligte, Ausgabe, Dateien, Funktionen, Kräfte and the Lagemeldung (#836).
- [#855](https://github.com/CodeForFire/lagebuch/pull/855) - Values in Führung-Organisation, Kontakte, Links and the CO-Messung Messreihe can be selected and copied, and a right-click on a contact's call button copies the number (#836).
- [#856](https://github.com/CodeForFire/lagebuch/pull/856) - Dragging a Fahrzeug or an Abschnitt near the edge of the Einsatzleitung board now scrolls it, so an Abschnitt outside the visible area can still be reached on a small screen (#826).
- [#858](https://github.com/CodeForFire/lagebuch/pull/858) - On the Führung board, Kräfte with the status Bereitstellungsraum that sit in no Abschnitt now appear in every Bereitstellungsraum, marked until a Raum is chosen, instead of only under „Nicht zugeordnet“ (#825).
- [#859](https://github.com/CodeForFire/lagebuch/pull/859) - In the Atemschutzüberwachung, the Sicherheitstrupp picker closes as soon as a Sicherheitstrupp is chosen, instead of staying open until it is dismissed by hand (#832).
- [#860](https://github.com/CodeForFire/lagebuch/pull/860) - In the Atemschutzüberwachung, a Trupp standing by as Sicherheitstrupp can no longer be given a Sicherheitstrupp of its own and shows whom it covers instead, and a Trupp that already has one is no longer offered as Sicherheitstrupp for another (#834).
- [#863](https://github.com/CodeForFire/lagebuch/pull/863) - A Funktion typed in FUNKTIONEN with an Abschnitt the Führung board has formed is placed there instead of in a Freitext-Abschnitt, the ABSCHNITT box suggests those Abschnitte, a Freitext-Abschnitt card on the board can be taken into the structure with ALS ABSCHNITT ÜBERNEHMEN, and its Funktionen, an EAL included, can be corrected again (#824).
- [#869](https://github.com/CodeForFire/lagebuch/pull/869) - Dependabot's NuGet updates run again: since the 32-bit Android build was added, every weekly job failed restoring the Android head on a runtime pack that does not exist, so no NuGet update pull request has been opened since 27 September.
- [#877](https://github.com/CodeForFire/lagebuch/pull/877) - On Android the screen no longer times out while an Einsatz is open in the app, so the tablet stays awake for the Atemschutz countdown and its Rückzugsalarm.
- [#889](https://github.com/CodeForFire/lagebuch/pull/889) - Führung → Organisation no longer marks a second TMO or DMO Funkgruppe orange when the Führungsstelle already shares another Funkgruppe of that kind with the übergeordnete Stelle, because one in common is enough (#887).
- [#892](https://github.com/CodeForFire/lagebuch/pull/892) - A Funkgruppe on a Führung board card reads on one line instead of breaking before its Kurzwahl, now that the card's TMO, DMO and other details sit below AUFLÖSEN rather than beside it.
- [#901](https://github.com/CodeForFire/lagebuch/pull/901) - The Führung board calls an Unterabschnitt's Leiter UEAL instead of the invalid UAL.
- [#921](https://github.com/CodeForFire/lagebuch/pull/921) - On Android the launcher icon is now an adaptive icon with a monochrome layer, so it follows the system's themed icons on Android 13 and later instead of staying the only full-colour icon on the home screen.
- [#942](https://github.com/CodeForFire/lagebuch/pull/942) - The Stammdaten editor's Messgase unit field opens as a dropdown of every known unit, and a duplicate or nameless gas is now named inside the Messgase section, marked on its rows and given as the reason on the greyed-out SPEICHERN button.
- [#943](https://github.com/CodeForFire/lagebuch/pull/943) - The Führung board's Funk-Check now flags a TMO or DMO Funkgruppe entered on only one side as not shared, and marks the Einsatzleitung Feuerwehr's own Funkgruppen against the partner Einsatzleitungen, naming any partner it shares none with.
- [#944](https://github.com/CodeForFire/lagebuch/pull/944) - A Fahrzeug made the Einsatzleitung's Führungsfahrzeug, by drag-and-drop or in ERREICHBARKEIT BEARBEITEN, now gives an empty Rufname its Funkrufname and no longer shows as nicht zugeordnet on the Führung board or in the Bericht.
- [#945](https://github.com/CodeForFire/lagebuch/pull/945) - The Kräfte tab's Fahrzeug dropdown keeps one width while scrolling, sized to its longest Funkrufname and Wache, instead of growing and shrinking with the vehicles currently in view.
- [#984](https://github.com/CodeForFire/lagebuch/pull/984) - Taking a Fahrzeug off the Lagekarte now asks for confirmation first, so a slip of the finger during an Einsatz no longer loses its position (#965).
- [#986](https://github.com/CodeForFire/lagebuch/pull/986) - Atemschutz no longer lets the same Trupp be listed twice: a Trupp not yet abgenommen with the same Funkrufname and Trupp-Art is refused at Bereitstellung with a message naming it, the Trupp-Art flyout leaves out the choice that would collide, and the ETB line for a Trupp-Art change names the Trupp by its full name (#968).
- [#987](https://github.com/CodeForFire/lagebuch/pull/987) - The Kräfte tab's Fahrzeug field now accepts typing and filters the Stammdaten vehicles by Funkrufname or Wache, like every other suggestion field (#967).

### Security

- [#787](https://github.com/CodeForFire/lagebuch/pull/787) - Attachment bytes that no attachment names any more, left behind by a crash or a failed wipe during a removal, are now wiped when the Einsatz is opened, and an upload whose attachment was removed while it arrived is refused instead of stored (#761).
- [#788](https://github.com/CodeForFire/lagebuch/pull/788) - A joined client's upload is now spooled only into a temp folder that is owner-only and not a symbolic link, the same checks the folder for opened attachments already had, so another local user can no longer plant that folder in advance (#763).


## [0.9.2] - 2026-11-02

A patch release with one fix: antivirus software on Windows quarantined a documentation file
that the 0.9.1 installer carried, which blocked the install. The app itself is unchanged, and so
are the file format and the sync protocol.

### Fixed

- [#864](https://github.com/CodeForFire/lagebuch/pull/864) - The installed app no longer ships XML documentation files, one of which contained a right-to-left override character that antivirus software quarantined as an extension-spoofing script.


## [0.9.1] - 2026-10-22

A patch release with the first field reports on 0.9.0, all of them about the screen and the
keyboard. Tab now follows each screen from top to bottom and enters only a grid's selected row,
the Links search and dialog actions sit where the eye starts, a read-only file puts WEITER
BEARBEITEN first, and the Funktionen read in the order they are called out. Phone numbers read
the DIN 5008 way and dial as +49, alarm tones can be muted per device, and the Stammdaten keep
manual sorting only where the order is used. No file-format or sync change: 0.9.0 and 0.9.1
devices still share an Einsatz.

### Added

- [#707](https://github.com/CodeForFire/lagebuch/pull/707) - ÜBER has a device-local "Alarmtöne stumm schalten" checkbox that silences every alarm cue, the Rückzugsalarm included, and the Einsatz footer shows "Alarmtöne stumm" while it is on (#699).
- [#717](https://github.com/CodeForFire/lagebuch/pull/717) - Phone numbers in Kontakte and in the Bericht's Funktionen and Beteiligte tables now read the DIN 5008 way (such as 0171 2345678 or +49 89 1234567-12), and dialling a contact hands the dialer an international +49 number (#700).

### Changed

- [#705](https://github.com/CodeForFire/lagebuch/pull/705) - In a file opened read-only, WEITER BEARBEITEN is now the highlighted primary button straight after the NUR LESEN tile instead of a quiet button at the far end of the row (#697).
- [#709](https://github.com/CodeForFire/lagebuch/pull/709) - The Funktionen grid, the phone cards, the add form with its Tab order and the Bericht now read Funktion, Abschnitt, Name, Funkrufname, Handynummer, then the times (#696).
- [#712](https://github.com/CodeForFire/lagebuch/pull/712) - The Links search now follows the title on the left as on Kontakte, and the actions in dialogs and the Wohnung editor start at their left edge with the primary button first, so a wide window no longer pushes them away from the fields they submit (#693, #694).
- [#716](https://github.com/CodeForFire/lagebuch/pull/716) - Ctrl+1 … Ctrl+0 now open the rail entries in the order shown, Checklisten included, so the hints still read 1, 2, 3 after the Stammdaten Navigation reorders or hides modules.

### Removed

- [#706](https://github.com/CodeForFire/lagebuch/pull/706), [#718](https://github.com/CodeForFire/lagebuch/pull/718) - The Stammdaten editor no longer offers moving entries up and down outside Navigation, the Einheiten-Status, the Checklisten and Links; existing entries keep their stored order and a new entry is added at the end (#698, #715).

### Fixed

- [#708](https://github.com/CodeForFire/lagebuch/pull/708) - Tab now follows each screen from top to bottom: from the header bars it enters the module rail and then the module, and an entry form's last button leads on to the footer instead of back up to the list's row buttons, in every module and in the Stammdaten editor; Shift+Tab from a module's first control returns to the rail again, and a Kontakte row reaches its phone number before the mail button beside it, and a grid no longer leaves its focus ring on a row's first cell once Tab moves on to that row's buttons (#695).
- [#711](https://github.com/CodeForFire/lagebuch/pull/711) - Kräfte: a STATUS combo clicked in a grid row keeps the keyboard, so after choosing a status Down steps to the next one instead of moving the grid's cursor to the next row (#536).
- [#725](https://github.com/CodeForFire/lagebuch/pull/725) - Tab into a grid (ETB, Aufgaben, Funktionen, Kräfte, Atemschutz) now enters the selected row's buttons and then moves on, instead of walking every row and, after a scroll, walking them bottom-up from wherever the grid last built a row (#724).


## [0.9.0] - 2026-10-20

Security and trust. Attachments now stay inside their limits at every step: Android opens and
shares only checked copies in the app's private temp folder, refuses an oversized pick or
Stammdaten import while it is being copied, and a joined device deletes the files it pulled
from the host when it leaves. A crash leaves a small report without personal data that the
Startseite offers on the next start, and failures in sharing, export and the Dateien tab now
say in German what went wrong. CI restores every dependency against pinned hashes. Alongside
that come the findings of the latest Übung: Atemschutz buttons that ignore a double-click, a
Rückzugsalarm that shows it was acknowledged, a due Aufgabe that keeps reminding, Stammdaten
and module lists that no longer freeze on long rosters, and a command bar that fits a phone
in landscape. The sync protocol is unchanged at 7, so 0.9.0 and 0.8.x devices share an
Einsatz.

### Added

- [#631](https://github.com/CodeForFire/lagebuch/pull/631) - Über gains a "Ton testen" button that plays the Rückzugsalarm once and says plainly when this device cannot play any sound, and the Linux package now depends on alsa-utils instead of only recommending it (#603).
- [#635](https://github.com/CodeForFire/lagebuch/pull/635) - A crash now leaves a small report holding only the app version, time, OS and each exception's type and stack trace, never its message, and the next start points to it on the Startseite (#300).

### Changed

- [#606](https://github.com/CodeForFire/lagebuch/pull/606) - The incident file writer was restructured to clear a static-analysis finding, with no change to the saved file.
- [#608](https://github.com/CodeForFire/lagebuch/pull/608) - The 25 MB attachment limit and its error message are now defined once, so a file over the limit reads the same whether it was added from disk or over the sync connection (#343).
- [#610](https://github.com/CodeForFire/lagebuch/pull/610) - The CO-Messprotokoll editor records the Schlüssel as Vorhanden, Keiner or Unbekannt, so a Wohnung marked by mistake can be set back to unknown; the PDF and the incident file are unchanged.
- [#628](https://github.com/CodeForFire/lagebuch/pull/628) - Stopping sharing now asks first, because it disconnects every joined device and the ✕ that triggers it is easy to hit by mistake (#604).
- [#661](https://github.com/CodeForFire/lagebuch/pull/661) - Atemschutz: after ALARM QUITTIEREN the Rückzugsalarm banner now shows that the alarm is acknowledged — the button turns into a disabled "QUITTIERT" and the glow goes — until another Trupp trips the alarm again (#654).
- [#666](https://github.com/CodeForFire/lagebuch/pull/666) - Sharing and PDF export failures now say in German what went wrong and what to do — port in use, no network, no write access, file still open, disk full — instead of showing the raw exception text, and the status line wraps so the reason is readable on a tablet without hover (#655).
- [#667](https://github.com/CodeForFire/lagebuch/pull/667) - Esc or ABBRECHEN in the CO-Messprotokoll reading editor and in the Einsatzdaten dialog now asks "Änderungen verwerfen?" before throwing away typed input, with focus on ABBRECHEN, while an untouched editor still closes straight away (#652).
- [#675](https://github.com/CodeForFire/lagebuch/pull/675) - An alarming Atemschutz Trupp now colours its whole grid row, and on a phone its whole card, in the signal hue, including while it is selected, instead of only its RESTZEIT and STATUS text (#669).
- [#676](https://github.com/CodeForFire/lagebuch/pull/676) - A due Aufgabe now repeats its cue every minute until it is ERLEDIGT or put off with +5 MIN, instead of sounding once and never again, and several overdue Aufgaben share one cue (#659).
- [#679](https://github.com/CodeForFire/lagebuch/pull/679) - The task dialog now says Aufgabe like the rest of the app, and the Atemschutz short labels Si., akt. and Abfrage and the Rückzugsdruck setting explain themselves in tooltips (#605).
- [#681](https://github.com/CodeForFire/lagebuch/pull/681) - Suggestion fields such as the ETB's VON now look and open like the dropdowns in KRÄFTE: switching to ETB, FUNKTIONEN or ATEMSCHUTZ no longer drops a list over the screen, which opens on a click, on typing or with the down arrow instead.
- [#687](https://github.com/CodeForFire/lagebuch/pull/687) - The Stammdaten editor builds only the Fahrzeuge and Personal rows on screen, so a long roster opens without a pause, while Tab, Shift+Tab and + HINZUFÜGEN still reach every row.

### Fixed

- [#609](https://github.com/CodeForFire/lagebuch/pull/609) - On macOS and Linux, a voice alarm whose audio player hangs is now stopped after its time runs out instead of holding a thread until the app exits (#296).
- [#622](https://github.com/CodeForFire/lagebuch/pull/622) - The Bericht's Gesamtstärke now counts Zugführer separately, in the same Zugführer/Führungskraft/Mannschaft/Gesamt notation as each unit's row and the Kräfte view, instead of leaving them out and adding them to Mannschaft (#621).
- [#624](https://github.com/CodeForFire/lagebuch/pull/624) - Atemschutz: a double-click on RÜCKZUG no longer also triggers ABGENOMMEN, which used to end the Trupp's monitoring in the same gesture (#601).
- [#632](https://github.com/CodeForFire/lagebuch/pull/632) - Atemschutz: a double-click on IM EINSATZ no longer also records an empty Druck or calls RÜCKZUG, because every Atemschutz action button now ignores the second press of a double-click or double-tap (#630).
- [#633](https://github.com/CodeForFire/lagebuch/pull/633) - Failures in the Dateien tab now say in German what failed before the cause, and a joined device that sends an unknown id gets one fixed German reason back instead of the host's exception text (#602).
- [#638](https://github.com/CodeForFire/lagebuch/pull/638) - On Android, the Rückzugsalarm, Druckabfrage, Leitstelle reminder and "Aufgabe fällig" now speak the same voice cues as the desktop on the alarm volume, one after another, instead of staying silent, and "Ton testen" reports whether a cue actually played (#637).
- [#639](https://github.com/CodeForFire/lagebuch/pull/639) - On Android the crash notice on the Startseite now offers the report through the share sheet (TEILEN) instead of naming a path in the app's own storage that no file manager can reach (#636).
- [#649](https://github.com/CodeForFire/lagebuch/pull/649) - The command bar no longer runs off the right edge between 640 and 1017 dp, so NEUER EINSATZ and ÜBER can be reached on a phone in landscape, a tablet in portrait and a narrow window: the bar now drops its descriptor first and folds into MEHR below 880 dp (#648).
- [#660](https://github.com/CodeForFire/lagebuch/pull/660) - ERLEDIGT in the "Aufgabe fällig" bar now offers the same undo notice as ticking the task off in the grid, so completing the wrong task by a reflex click can be taken back (#653).
- [#662](https://github.com/CodeForFire/lagebuch/pull/662) - Kräfte: closing the Stärke-correction flyout without ÜBERNEHMEN now puts the recorded Stärke back into the row, instead of leaving typed values on screen that the header total and the Einsatz never had (#651).
- [#663](https://github.com/CodeForFire/lagebuch/pull/663) - Führung & Funktionen: correcting a picked name now replaces the phone and Funkrufname the Stammdaten filled in for the previous person, or clears them if the new name matches nobody, while values typed by hand are kept (#656).
- [#664](https://github.com/CodeForFire/lagebuch/pull/664) - Stammdaten: a personnel row with a Vorname, phone or other field but no Nachname now blocks SPEICHERN and is named in the banner ("Person ohne Nachname: Zeile 4"), instead of being dropped without a word on save (#650).
- [#671](https://github.com/CodeForFire/lagebuch/pull/671) - A failed attempt to share an incident in the network, for example because another window already holds the port, no longer leaves a half-started host attached to the incident, so a later successful share counts every change once (#665).
- [#672](https://github.com/CodeForFire/lagebuch/pull/672) - On a phone, the card of a Funktion that is still running no longer shows "BIS —", so it no longer reads as ended (#668).
- [#673](https://github.com/CodeForFire/lagebuch/pull/673) - A timer typed for an Aufgabe now survives a change of Dringlichkeit, and the next Aufgabe starts from the Dringlichkeit default again instead of silently reusing it (#658).
- [#674](https://github.com/CodeForFire/lagebuch/pull/674) - Screen readers now hear each CO-Messprotokoll unit tile by its unit and state and each Checkliste tab with whether it is vollständig or unvollständig, and the remove confirm names what it removes ("Kraft entfernen?", "Beteiligten entfernen?", "Datei entfernen?") instead of "Bestätigen" (#670).
- [#677](https://github.com/CodeForFire/lagebuch/pull/677) - The Stammdaten editor now shows every duplicate Funkrufname in its banner and says why IMPORTIEREN cannot run while changes are unsaved, instead of leaving the buttons grey without a reason (#657).
- [#678](https://github.com/CodeForFire/lagebuch/pull/678) - The Kräfte view now spells out ZF, GF and AGT and the Zugführer/Gruppenführer/Mannschaft/Gesamt notation in tooltips, names each Stärke field for screen readers, and labels GF as Gruppenführer instead of Führungskräfte in the Stärke correction (#605).
- [#684](https://github.com/CodeForFire/lagebuch/pull/684) - Clearing the selected Fahrzeug in Kräfte now also empties the Wache, Funkrufname and Stärke it had filled in, instead of leaving the old vehicle's values behind.
- [#686](https://github.com/CodeForFire/lagebuch/pull/686) - Leaving a long Stammdaten category such as Fahrzeuge or Personal no longer freezes the editor for a second or more.
- [#688](https://github.com/CodeForFire/lagebuch/pull/688) - Leaving a module that holds many entries — Beteiligte, Dateien or Kontakte on the desktop, or any card list in the phone layout — no longer freezes the app for seconds, and every module switch is about 100 ms faster (#685).

### Security

- [#607](https://github.com/CodeForFire/lagebuch/pull/607) - CI now restores NuGet packages against committed lock files with content hashes and installs its Python tooling with pinned hashes, so a tampered or substituted dependency fails the build.
- [#611](https://github.com/CodeForFire/lagebuch/pull/611) - On Android, ÖFFNEN and sharing now refuse an attachment copy that is not an allow-listed regular file inside the app's private temp folder, opened copies older than a day are removed at startup, and on desktop Linux and macOS that temp folder is now readable by its owner only (#289).
- [#625](https://github.com/CodeForFire/lagebuch/pull/625) - A joined device now deletes the attachments it pulled from the host when it leaves the incident, and clears any a crashed run left behind on the next start (#382).
- [#627](https://github.com/CodeForFire/lagebuch/pull/627) - On Android, a picked attachment over the 25 MB limit and a Stammdaten import over the new 5 MB limit are now refused while they are being copied rather than after they are on the device, and the app no longer keeps a copy of every file ever attached (#407).


## [0.8.1] - 2026-10-07

A patch release for Windows: the 0.8.0 installer was a 32-bit package and installed into
`Program Files (x86)`. 0.8.1 is a real 64-bit package; installing it over 0.8.0 moves Lagebuch
to `Program Files`. Nothing else changes from 0.8.0.

### Fixed

- [#574](https://github.com/CodeForFire/lagebuch/pull/574) - The Windows installer is now a 64-bit package and installs into `C:\Program Files\Lagebuch`. Up to 0.8.0 it was built as a 32-bit package despite its `-x64` name and landed in `C:\Program Files (x86)\Lagebuch`; installing the new version over it removes the old one.

## [0.8.0] - 2026-10-06

Keyboard control. A Lagebuchführer at the ELW laptop can now run an Einsatz without reaching
for the mouse: every dialog and inline panel takes focus, keeps Tab inside, closes on Esc and
gives focus back; Enter submits every entry form and returns to its first field; the suggestion
fields follow one keyboard model; a Druckkontrolle is recorded from the keyboard; the lists answer
to row keys; global shortcuts open modules and jump to the most urgent warning, with F1 listing
them all; and keyboard focus is visible everywhere. An Aufgabe can now be edited after it was
created. That edit travels over sync, so the sync protocol rises to 7 and every device in a shared
Einsatz needs 0.8.0.

### Added

- [#558](https://github.com/CodeForFire/lagebuch/pull/558) - A Druckkontrolle can now be recorded from the keyboard: the Druckabfrage and Rückzugsalarm bars put the caret in that Trupp's Druck field, Enter records the value and moves on to the next due Trupp, an empty field says so instead of recording the last reading again, and a Druck that rises or falls faster than air can (27 typed for 270) is asked about once before it is recorded (#539).
- [#564](https://github.com/CodeForFire/lagebuch/pull/564) - The ETB, Kräfte, Funktionen and Aufgaben lists now answer to row keys: Enter or F2 opens a row's edit, Stärke or transfer, Del asks before removing a Kräfte unit and does nothing on an ETB entry, and Space ticks an Aufgabe off, which a RÜCKGÄNGIG notice or Ctrl+Z takes back for a few seconds (#543).
- [#565](https://github.com/CodeForFire/lagebuch/pull/565) - Enter now opens the selected recent file on the start screen, and the arrow keys move across the CO-Messung matrix — left and right between the Wohnungen of a floor, up and down between floors — so a Wohnung is reached and opened without tabbing through every tile before it (#543).
- [#567](https://github.com/CodeForFire/lagebuch/pull/567) - Global keyboard shortcuts: Ctrl+1 … Ctrl+0 open a module whatever its place on the rail, Ctrl+Tab and Ctrl+Shift+Tab walk the rail, Ctrl+N starts an ETB entry in VON, F9 goes to the most urgent warning (Rückzugsalarm, Druckabfrage, Aufgabe, ILS Rückmeldung), and F1 or the ? button in the command bar lists them all, with each module's key shown on the rail (#544).
- [#569](https://github.com/CodeForFire/lagebuch/pull/569) - An Aufgabe can now be corrected after it was created — Wichtigkeit, Dringlichkeit, Zugeteilt an and the text, in a panel below the list opened with the pencil, Enter or F2, while the list keeps its priority colours — and +5 MIN, in that panel and on the Aufgabe-fällig bar, puts a task off by five minutes; Wichtigkeit and Dringlichkeit are now picked on a coloured Niedrig | Mittel | Hoch scale everywhere, and because a joined device can send these edits the sync protocol rises to 7, so every device in a shared Einsatz needs this version (#246).

### Changed

- [#554](https://github.com/CodeForFire/lagebuch/pull/554) - Keyboard focus is now visible on every control as a cyan edge of its own, shown only when moving by keyboard, and text fields no longer use the emergency red for focus (#541).
- [#559](https://github.com/CodeForFire/lagebuch/pull/559) - Enter now submits every entry form from any of its fields, including Kräfte with a FAHRZEUG picked; after the entry is added, focus goes back to the form's first field (VON in the ETB, WICHTIGKEIT in Aufgaben), and when an entry is refused, it goes to the first field that is missing; Kräfte keeps FEUERWEHR for the next unit (#540).
- [#562](https://github.com/CodeForFire/lagebuch/pull/562) - Suggestion boxes follow one keyboard model: Enter submits in one press while the list is open with nothing picked, a single match that starts with what was typed is completed inline with the added text selected so Tab or Enter takes it and Backspace drops it, and Shift+Tab never takes a match (#466).

### Fixed

- [#555](https://github.com/CodeForFire/lagebuch/pull/555) - Every dialog now takes keyboard focus when it opens, keeps Tab inside, closes on Esc and returns focus to where it was opened; the task dialog no longer leaves typing going into the ETB field behind it, and Enter on a remove confirmation cancels instead of confirming (#538).
- [#557](https://github.com/CodeForFire/lagebuch/pull/557) - The ETB edit panel, the Funktionen handover and the CO-Messung panels (add or remove a Haus, remove a Geschoss, the Wohnung editor) now take keyboard focus when they open, close on Esc and return focus to the button that opened them, and Esc on a Wohnungen spinner cancels the removal it asked about (#538).
- [#563](https://github.com/CodeForFire/lagebuch/pull/563) - Focus now stays where the Lagebuchführer left it: the rail can be arrowed through without a module taking the caret, a module's first field is focused only when it is opened by click or from a warning bar (now also in Aufgaben, Beteiligte and Links), a read-only flip keeps the open module, focus returns after a reconnect, and the ETB filter keeps the selected row (#542).
- [#566](https://github.com/CodeForFire/lagebuch/pull/566) - In the Stammdaten editor, Entfernen now asks before removing a filled row, as every other remove in the app does, and "+ HINZUFÜGEN" puts the caret in the row it adds instead of leaving focus on the button (#543).
- [#568](https://github.com/CodeForFire/lagebuch/pull/568) - The PDF export dialog opens with focus on EXPORTIEREN, so Enter exports instead of unticking the first section (#545).


## [0.7.1] - 2026-10-02

A patch release so the 0.7 line can be published on Google Play: Play automatic protection
refused the 0.7.0 bundle for its Android 6.0 floor. Nothing else changes from 0.7.0.

### Changed

- [#551](https://github.com/CodeForFire/lagebuch/pull/551) - The Android app now requires Android 7.0 (API 24), the minimum Google Play accepts for a new release, so the 0.7 line can be published there (#550).


## [0.7.0] - 2026-10-01

Stability under a large incident and the rest of the Übung feedback. The Kräfte, Funktionen,
Aufgaben, ETB and CO-Messung lists now update in place instead of being rebuilt, so a change
from anywhere in the Einsatz no longer throws away the selection, the focus or an open editor;
saves are cheaper and the Übersicht no longer probes every recent file on the UI thread.
Devices sync whenever their protocol versions overlap rather than only on identical app
versions, and joining is harder to attack and easier to use: a global PIN budget, one host
identity per install and a two-step join. Alongside that come the Kontakte module and the
BETEILIGTE tab, a Lagebuchführer handover without leaving the incident, required-field
markers, a Rückmelde timer that can restart from the ETB, a phone layout, and closing an
Einsatz straight into the PDF protocol.

### Added

- [#452](https://github.com/CodeForFire/lagebuch/pull/452) - A new Kontakte module lists the Personal Stammdaten as a searchable directory that finds a person by name, Funktion, Funkrufname, number or the new free-text Notiz, highlights why each entry matched, and hands the number or the new e-mail field to the device's phone or mail app, with both fields edited and validated in the Stammdaten editor (#451).
- [#472](https://github.com/CodeForFire/lagebuch/pull/472) - The incident header now shows who documents on this device, and a new Lagebuchführer can take over without leaving the incident, with the handover logged in the ETB and the name picked from own personnel (#469).
- [#480](https://github.com/CodeForFire/lagebuch/pull/480) - A joined device's home screen shows where it was last connected — host, Stichwort and time — with a Neu verbinden button that reopens the connect dialog with host and PIN pre-filled and a button that forgets the connection again, and while connected the incident header names the host (#464).
- [#484](https://github.com/CodeForFire/lagebuch/pull/484) - When an Aufgabe falls due, the app now says "Aufgabe, fällig" instead of playing a plain tone, and a header bar visible from every tab names the task and who it is assigned to, opens it in the Aufgaben tab on a tap, and marks it done with ERLEDIGT (#460).
- [#486](https://github.com/CodeForFire/lagebuch/pull/486) - Stammdaten vehicles and personnel can be marked as own or foreign with a new EIGEN checkbox, and the Lagebuchführer name suggestions now list own personnel only (#458).
- [#496](https://github.com/CodeForFire/lagebuch/pull/496) - A new BETEILIGTE tab keeps a per-Einsatz list of people involved who are not forces, such as the house owner, the vehicle owner or the police contact, with name, phone number and a note that sync to joined devices and appear as their own section in the PDF report, without writing an ETB line.
- [#498](https://github.com/CodeForFire/lagebuch/pull/498) - Closing an Einsatz on the desktop can now go straight on to the final PDF and open the mail program with it attached and a subject prefilled from the Einsatzdaten.
- [#499](https://github.com/CodeForFire/lagebuch/pull/499) - Required fields carry a red asterisk next to their caption, so a missing entry is visible before pressing the button, and screen readers announce them as required (#414).
- [#500](https://github.com/CodeForFire/lagebuch/pull/500) - An incident can be taken off the Home screen's ZULETZT VERWENDET list, from its row or from the banner shown when it fails to open, without touching the file (#481).
- [#504](https://github.com/CodeForFire/lagebuch/pull/504) - A Funktion can be marked in the Stammdaten as unique per Einsatz or per Abschnitt (#470), so assigning one that is already held offers the Übergabe instead of a second holder; a duplicate that arrives from an older Einsatzdatei, an import or another device is marked in the grid, with the Übergabe live on that row.
- [#506](https://github.com/CodeForFire/lagebuch/pull/506) - The Atemschutz table in the PDF report shows each Trupp's status, the time of its last Druckabfrage and its Messreihe (#426).
- [#512](https://github.com/CodeForFire/lagebuch/pull/512) - The Einsatz abschließen dialog now offers to export the PDF protocol right away, with sending it by e-mail as an optional follow-up, so a closed incident no longer leaves without a protocol (#425).
- [#519](https://github.com/CodeForFire/lagebuch/pull/519) - Links in the Stammdaten can carry an optional group such as Gefahrgut or Karten, and the LINKS tab shows them under collapsible group headers with buttons to expand or collapse them all, puts ÖFFNEN next to each link's name instead of at the far edge of the row, and tints every other row (#518).
- [#520](https://github.com/CodeForFire/lagebuch/pull/520) - The CO-Messprotokoll Struktur toolbar gains OG ENTFERNEN and UG ENTFERNEN, which remove the highest Obergeschoss or lowest Untergeschoss straight away when it is empty, ask first and name each Wohnung with recorded data when it is not, and log the removed floor with what it carried in the ETB (#443).
- [#521](https://github.com/CodeForFire/lagebuch/pull/521) - An ETB entry addressed to the Leitstelle now offers to restart the Rückmelde timer without writing the Rückmeldung a second time (#415), and the Leitstelle's name — "ILS" by default — is configurable in the Stammdaten settings and used throughout the Rückmeldung header, while the spoken reminder now says „Rückmeldung an die Leitstelle" (#400).

### Changed

- [#473](https://github.com/CodeForFire/lagebuch/pull/473) - While an incident is shared, the header shows only the PIN, and the address other devices dial now opens with a click on it; on a narrower window the header moves the Lagebuchführer, sharing and status onto a second line instead of drawing them on top of the Stichwort.
- [#476](https://github.com/CodeForFire/lagebuch/pull/476) - Leaving an open, editable incident through ÜBERSICHT, STAMMDATEN, ÖFFNEN, NEUER EINSATZ or VERBINDEN now asks first, and leaving an incident always ends its sharing, so clients no longer stay attached to a session the host has left and a new share gets a fresh PIN (#463).
- [#483](https://github.com/CodeForFire/lagebuch/pull/483) - Two devices now sync whenever their wire contracts are compatible instead of only when their app versions match exactly, so a phone still waiting on a Play Store update can join a newer desktop host, and a genuinely incompatible pair is refused with a message naming which device to update.
- [#485](https://github.com/CodeForFire/lagebuch/pull/485) - The header notifications share one design: a countdown that is only running (ILS-Rückmeldung, next Druckabfrage) is a quiet readout on one strip, and anything due or alarming becomes a row whose tile lights up amber when it needs action and red only for the Rückzugsalarm and failed saves, with the tiles aligned in one column and reduced to icons on a phone.
- [#487](https://github.com/CodeForFire/lagebuch/pull/487) - On a phone the app now lays itself out for one: the module rail becomes a bottom navigation bar with the rest behind MEHR, the command bar keeps NEUER EINSATZ and folds its other actions into an overflow, the Einsatztagebuch, Kräfte, Atemschutz, Aufgaben, Funktionen and Dateien read as one card per row instead of a grid built for the ELW monitor, each add-entry dock opens as a stacked sheet that closes again once the entry is saved, the Stammdaten editor drills into a category instead of squeezing its rail beside it, and the soft keyboard no longer covers the field being filled.
- [#495](https://github.com/CodeForFire/lagebuch/pull/495) - The ETB no longer asks for a RICHTUNG: the field is gone from the entry dock, the ETB grid and the PDF, and manually added entries are recorded as internal.
- [#501](https://github.com/CodeForFire/lagebuch/pull/501) - Joining a shared Einsatz now asks for the device and PIN first and, once the host is reached, names the Einsatz being joined and suggests the host's own personnel and Funkrufnamen for the Lagebuchführer (#459).
- [#507](https://github.com/CodeForFire/lagebuch/pull/507) - The Aufgaben field Zugeteilt suggests only Funkrufnamen and names, written "Nachname, Vorname" as everywhere else, and no longer Funktionen (#468).
- [#515](https://github.com/CodeForFire/lagebuch/pull/515) - The Übersicht no longer opens every recently used Einsatz file before it first appears; the list shows up at once and the lock marker for closed Einsätze fills in right after, without the list reordering (#291).
- [#523](https://github.com/CodeForFire/lagebuch/pull/523) - The spoken "Aufgabe fällig" cue uses a new, clearer voice recording.
- [#525](https://github.com/CodeForFire/lagebuch/pull/525) - Saving a long Einsatz is cheaper: a burst of edits writes only the latest state, and each write reuses its SQL statements and skips re-migrating a file already migrated this session (#290).
- [#528](https://github.com/CodeForFire/lagebuch/pull/528) - Checklisten sync their items from one incident change handler per list instead of one per item (#293).

### Fixed

- [#455](https://github.com/CodeForFire/lagebuch/pull/455) - A joined device no longer drops back to the start page after a brief network outage and no longer sits unnoticed on a stale Stand: it reconnects, discards out-of-order updates, checks itself against the host every ten seconds, shows in the footer whether its Stand is confirmed, and reports a change the host did not take with the host's reason, which needs host and joined devices on sync protocol 4 (#295).
- [#457](https://github.com/CodeForFire/lagebuch/pull/457) - On Windows 10 the window's title bar is now dark as well instead of white.
- [#477](https://github.com/CodeForFire/lagebuch/pull/477) - A joined device can now export the PDF from the synced Einsatzdaten but can no longer close the host's incident, which the host now refuses, and a PDF of a still-open incident is marked as Zwischenstand (#465).
- [#478](https://github.com/CodeForFire/lagebuch/pull/478) - The Android app now reports the version it was built from — `versionCode` and `versionName` were pinned in `AndroidManifest.xml`, which silently overrode the release workflow and left every published APK identifying itself as 0.1.0, build 1 — and the build now also produces the signed Android App Bundle that Google Play requires, with the APK extracted from that same bundle.
- [#488](https://github.com/CodeForFire/lagebuch/pull/488) - The Android app can now be installed on devices with a 32-bit ARM system, such as the Samsung Galaxy Tab A, which Google Play had listed as incompatible.
- [#503](https://github.com/CodeForFire/lagebuch/pull/503) - Joined devices no longer warn about a possible man-in-the-middle every time the host restarts its share or starts a new incident, because the host now keeps one key per install; a genuinely different host shows a Kennung to compare against the host's screen before it is trusted.
- [#510](https://github.com/CodeForFire/lagebuch/pull/510) - The Stammdaten editor's IMPORTIEREN button no longer stays greyed out once Stammdaten already exist; importing over existing data now asks for confirmation first, since the file replaces every category (#509).
- [#514](https://github.com/CodeForFire/lagebuch/pull/514) - Saving an edited ETB entry works again — the Speichern button in the edit panel stayed greyed out and Enter did nothing, because opening the panel never told the button to re-check (#467).
- [#516](https://github.com/CodeForFire/lagebuch/pull/516) - The Übersicht's last-connection row now matches the recent files in spacing, type and remove icon, and the intro mentions reconnecting to an Einsatz on another device.
- [#524](https://github.com/CodeForFire/lagebuch/pull/524) - The copies an attachment leaves in the system temp directory when it is opened are now deleted the next time the desktop app starts, instead of piling up there indefinitely (#383).
- [#530](https://github.com/CodeForFire/lagebuch/pull/530) - CO-Messung: an open WOHNUNG BEARBEITEN sidebar, and the value typed into it, now survives an unrelated change elsewhere in the incident, such as a new ETB line or an edit arriving from a joined device (#241).
- [#531](https://github.com/CodeForFire/lagebuch/pull/531) - Kräfte: a change saved anywhere in the Einsatz no longer clears the selected row or takes keyboard focus out of its STATUS box (#294).
- [#532](https://github.com/CodeForFire/lagebuch/pull/532) - Funktionen: a change saved anywhere in the Einsatz, or switching between current and all assignments, no longer clears the selected row in the grid (#294).
- [#533](https://github.com/CodeForFire/lagebuch/pull/533) - Aufgaben: a change saved anywhere in the Einsatz, checking off a task or switching the filter no longer clears the selected row in the list (#294).
- [#535](https://github.com/CodeForFire/lagebuch/pull/535) - Editing an ETB entry, on this device or another, no longer clears the row's selection in the journal or leaves its open history stale (#529).

### Security

- [#502](https://github.com/CodeForFire/lagebuch/pull/502) - After ten wrong share PINs across all devices the host stops accepting new joins until the Lagebuchführer draws a new PIN, which closes the way a peer with many addresses could guess the four-digit PIN, and it replaces the per-address backoff, so every wrong PIN a joining device enters counts and none is answered with a wait any more, while devices already joined keep working (#288).


## [0.6.0] - 2026-09-22

The findings of the first exercise, verifiable downloads and the Einsatzdaten dialog the PDF
report's "Adresse" line had been waiting for — plus the Sicherheitstrupp, Trupp-Typ rules that
live in the Stammdaten instead of in a Trupp's name, and a long run of corrections to the PDF
export, the Übersicht and the Stammdaten.

### Added

- [#313](https://github.com/CodeForFire/lagebuch/pull/313) - Stichwort, Einsatznummer, Straße
  and Ortsteil are edited together in one Einsatzdaten dialog from the workspace header, so the
  PDF's "Adresse" line is no longer always empty.
- [#316](https://github.com/CodeForFire/lagebuch/pull/316) - The join dialog prefills the host
  address from the last successful connection instead of starting empty.
- [#333](https://github.com/CodeForFire/lagebuch/pull/333) - Fictional sample data for a first
  try-out — `docs/samples/demo-stammdaten.json` and a matching `uebung.fwincident` — and a
  README that opens in German for ELW crews, with a demo GIF and a sourced comparison table.
- [#375](https://github.com/CodeForFire/lagebuch/pull/375) - Every release ships
  `SHA256SUMS.txt` and a Sigstore-backed build attestation for each installer, so a download
  can be verified while the packages are still unsigned.
- [#380](https://github.com/CodeForFire/lagebuch/pull/380) -
  `docs/datenschutz-und-sicherheit.md`, the German data-protection page for Kommandanten and
  kommunale Datenschutzbeauftragte, naming every category of personal data, where it is stored,
  what the multi-device connection transmits and the DSGVO classification.
- [#408](https://github.com/CodeForFire/lagebuch/pull/408) - Atemschutz records the
  **Sicherheitstrupp** as a real assignment instead of a word in the Trupp-Art, warning — never
  blocking — when a Trupp is in without one, and carrying it into the ETB and the PDF report.
- [#432](https://github.com/CodeForFire/lagebuch/pull/432) - The CO-Messprotokoll keeps a
  Messreihe per Wohnung instead of one overwritten number, each reading timed and attributed,
  printed in the PDF Verlauf and logged to the ETB as its own "Messung" entry.
- [#435](https://github.com/CodeForFire/lagebuch/pull/435) - Tapping either Atemschutz header
  banner opens the ATEMSCHUTZ tab, selects the Trupp the banner names and scrolls its row into
  view. (#422)

### Changed

- [#315](https://github.com/CodeForFire/lagebuch/pull/315) - "Feuerwehr / Wache" and
  "Funkrufname" in the Kräfte entry dock are plain text fields, because the dropdown they used
  to open only re-offered what the Fahrzeug picker already lists.
- [#318](https://github.com/CodeForFire/lagebuch/pull/318) - Wachen and Funkrufnamen are
  derived from the Fahrzeuge and the Personal roster instead of being maintained as separate
  Stammdaten lists.
- [#332](https://github.com/CodeForFire/lagebuch/pull/332) - The "ÖFFNEN" actions in the Links
  tab and the Über dialog share one URL-opening helper, so a link that cannot be opened is
  reported identically in both. (#302)
- [#356](https://github.com/CodeForFire/lagebuch/pull/356) - Each attached PDF in the exported
  report is prefixed with a caption page echoing its Files-list row. (#262)
- [#376](https://github.com/CodeForFire/lagebuch/pull/376) - The task list's high-priority and
  due text and the home view's accent gradient use the shared signal colour token instead of
  duplicating its hex value; rendered output is unchanged.
- [#390](https://github.com/CodeForFire/lagebuch/pull/390) - Every path is joined with
  `Path.Join` instead of `Path.Combine`, which silently discards everything before an argument
  that turns out to be rooted, and `IDE0059` is now a warning so a dead local fails the build.
- [#431](https://github.com/CodeForFire/lagebuch/pull/431) - Stammdaten hold 0..n named
  Checkliste-Vorlagen instead of a fixed Aufbau/Abbau pair, and a new **Navigation** category
  sets the order of the Einsatz sidebar and which entries it shows (schema V23; the ETB cannot
  be switched off).
- [#440](https://github.com/CodeForFire/lagebuch/pull/440) - The inert TRUPPNUMMER field is
  gone from the Atemschutz Bereitstellen row; the number is still assigned automatically and
  shown in the TRUPP column. (#416)

### Fixed

- [#310](https://github.com/CodeForFire/lagebuch/pull/310) - Linux: the desktop entry is
  complete and the app icon resolves in the menu and the dock — a real file per hicolor size
  plus the scalable SVG, and a dependency on `hicolor-icon-theme`.
- [#314](https://github.com/CodeForFire/lagebuch/pull/314) - The sync server binds dual-stack
  instead of IPv4 only, so a device reachable only over IPv6 can join a hosted incident.
- [#325](https://github.com/CodeForFire/lagebuch/pull/325) - Linux: the `.deb` declares the
  system libraries it actually needs, so a machine without a desktop environment no longer
  installs it successfully and then dies on a missing ICU package.
- [#329](https://github.com/CodeForFire/lagebuch/pull/329) - The four small preference files
  are written atomically, so a crash or a full disk mid-write can no longer leave a truncated
  file the next start reads as "nothing remembered". (#302)
- [#331](https://github.com/CodeForFire/lagebuch/pull/331) - A failed write to `trust.json` no
  longer leaves the running app trusting a host certificate the file does not record; the write
  now happens before the change is adopted in memory. (#302)
- [#334](https://github.com/CodeForFire/lagebuch/pull/334) - The PDF's Aufgaben section marks a
  task "FÄLLIG" against the moment the export was taken rather than the wall clock while the
  document renders, so exporting a closed Einsatz twice produces the same table. (#302)
- [#335](https://github.com/CodeForFire/lagebuch/pull/335) - Alarm cues get a dedicated thread
  each instead of queueing behind unrelated work on a saturated thread pool, where one could
  sit unplayed for seconds or outlast its own watchdog.
- [#355](https://github.com/CodeForFire/lagebuch/pull/355) - Kräfte: a unit's Status shows even
  when the Stammdaten no longer list it, and a Funktion matching the Stammdaten apart from case
  or stray spaces is recorded with the Stammdaten spelling. (#302)
- [#359](https://github.com/CodeForFire/lagebuch/pull/359) - CO-Messung: the empty-state
  message uses German typographic quotes and the missing comma before "um zu beginnen".
- [#371](https://github.com/CodeForFire/lagebuch/pull/371) - Handing the workspace view from
  one incident to another no longer lets the first incident's "weiter bearbeiten" prompt act on
  the second. (#302)
- [#372](https://github.com/CodeForFire/lagebuch/pull/372) - PDF export: the CO-Messprotokoll
  legend draws real colour swatches and a task is marked ● against ○, instead of borrowing ■
  and ✔ from whatever font the rendering machine happened to have.
- [#377](https://github.com/CodeForFire/lagebuch/pull/377) - A PDF export no longer fails
  outright because of a single character the report font cannot draw; such a character is left
  blank and the export completes.
- [#387](https://github.com/CodeForFire/lagebuch/pull/387) - A failing once-a-second update no
  longer takes the other ticker subscribers down with it, and the tick no longer allocates a
  fresh subscriber array every second. (#302)
- [#388](https://github.com/CodeForFire/lagebuch/pull/388) - Android: a file picked from
  another app goes through the same sanitiser as an attachment name from a joined device, so a
  name that only Windows rejects can no longer reach a Windows peer intact. (#302)
- [#389](https://github.com/CodeForFire/lagebuch/pull/389) - A joined device's attachment cache
  is capped at 500 MB instead of growing without limit across every Einsatz the tablet ever
  joined. (#302)
- [#392](https://github.com/CodeForFire/lagebuch/pull/392) - Android: picking a file that
  cannot be read reports an error line instead of taking the app down from inside Android's
  result callback. (#302)
- [#394](https://github.com/CodeForFire/lagebuch/pull/394) - The download-verification
  instructions name the `.dmg.sha256` path, instead of sending macOS users to a
  `SHA256SUMS.txt` that cannot contain their download.
- [#395](https://github.com/CodeForFire/lagebuch/pull/395) - Übersicht: the page no longer
  jumps sideways while scrolled, the "Zuletzt verwendet" list no longer has a scrollbar of its
  own, and the corner glow no longer renders as a grey rectangle with hard edges. (#376)
- [#396](https://github.com/CodeForFire/lagebuch/pull/396) - An Einsatzdatei written by a build
  from another development branch opens again: the app now reconciles a file's actual columns
  against the expected schema regardless of the recorded version.
- [#411](https://github.com/CodeForFire/lagebuch/pull/411) - Atemschutz: a Trupp-Typ carries
  its own Stärke and Einsatzzeit in the Stammdaten, so a brigade naming it `CSA Trupp` or
  `Chemietrupp` no longer gets a two-person Trupp accepted on the full 30 minutes. (#418)
- [#436](https://github.com/CodeForFire/lagebuch/pull/436) - Funktionen: the Übergabe panel's
  heading and arrow use `TextSecondary` instead of the half-transparent `TextMuted`, which was
  about 1.9:1 against the dark panel where WCAG AA asks for 4.5:1. (#413)
- [#437](https://github.com/CodeForFire/lagebuch/pull/437) - An empty required field says so
  instead of leaving the button grey and unexplained; the message explains and never blocks a
  running Einsatz. (#412)
- [#439](https://github.com/CodeForFire/lagebuch/pull/439) - ETB: the history lines of an
  amended entry use `TextSecondary` instead of the half-transparent `TextMuted`, which was
  practically unreadable on the dark panel. (#438)
- [#441](https://github.com/CodeForFire/lagebuch/pull/441) - Atemschutz: both header banners
  and the ETB lines naming a second Trupp lead with the Funkrufname, so it is clear which
  brigade's "Trupp 2" is being called, and the red Rückzugsalarm is truncated with an ellipsis
  instead of losing its reason off the edge. (#417)
- [#442](https://github.com/CodeForFire/lagebuch/pull/442) - CO-Messprotokoll: shrinking a
  Wohnungszahl asks which Wohnungen are to go, listing what each one holds, instead of silently
  deleting from the right — and **OG/UG HINZUFÜGEN** no longer drops every Wohnung above the
  building default. (#419)
- [#445](https://github.com/CodeForFire/lagebuch/pull/445) - Android: the published APK
  declares the `INTERNET` permission, without which "Einsatz beitreten" always failed on an
  installed Lagebuch — the SDK adds it to debug builds by itself, so it worked on every
  development device and no shipped one. (#381)

### Security

- [#386](https://github.com/CodeForFire/lagebuch/pull/386) - Attachment names are stripped of
  invisible formatting characters, not just control characters: U+202E and its relatives are
  `UnicodeCategory.Format` and survived the old filter, letting an executable render as
  "Lageplan exe.png". (#302)


## [0.5.0] - 2026-09-11

Attachment handling, PDF export control, more depth in CO-Messung and accessibility —
plus every P0/P1 fix from the 2026-09 architecture, security and performance review (#304).

### Added
- Drag and drop attachments onto the Dateien tab (#273)
- Delete an attachment, with a confirmation prompt (#271)
- PDF export: pick which sections go in, with progress and status feedback, and the incident
  remembers where it was last exported to (#269)
- CO-Messung: colour-coded ppm danger severity and a warning on implausible readings (#278)
- CO-Messung: per-floor unit counts and labels (#268)
- CO-Messung: an OG HINZUFÜGEN button to add upper floors (#263)
- A visible ÖFFNEN button on each recent-incidents row (#276)
- Search box on the Links tab, and ÖFFNEN now shows and says that it opens the system browser (#262, #275)
- Accessibility: AutomationProperties labelling and keyboard navigation for the Kräfte flyouts (#283)
- The project logo and slogan (#281)

### Changed
- CO-Messung: ABBRECHEN in the Wohnung editor now actually discards. Status, CO-Wert,
  Bezeichnung, Bewohnername and Schlüssel are buffered until FERTIG, so an intermediate or
  mistyped ppm reading no longer lands in the Einsatztagebuch. The tile previews the pending
  state while the sidebar is open. (#242)
- The PIN field on the join screen accepts digits only (#277)
- Removing a unit asks for confirmation first, and Kräfte/Stammdaten explain why a control is
  disabled or a label abbreviated (#257)
- Release notes are generated from this file's section for the tag being built (#261)
- Dependency updates across Avalonia, Microsoft.Data.Sqlite, the SignalR client and the test SDK

### Fixed
- Stop a Kraft's Stärke-Historie from duplicating on every save: each save was re-inserting
  the whole edit history on top of what was already on disk, so a file saved N times held N
  copies of every correction. Existing files are deduplicated the next time they are opened. (#279)
- Surface a failed background save (disk full, read-only, locked/corrupt DB) as a persistent
  red banner in the Einsatz workspace instead of silently leaving the incident unsaved (#280)
- Leaving an open Einsatz via the top command bar (ÜBERSICHT, STAMMDATEN, ÖFFNEN, NEUER EINSATZ,
  VERBINDEN) instead of the workspace's own "ZUR STARTSEITE" no longer leaks its subscription to
  the background save-failure store (#280)
- Navigating home no longer leaves the incident workspace running in the background: closing it
  now stops its once-a-second ticker (Atemschutz, Aufgaben, ILS-Erinnerung) and unsubscribes it
  from further changes, and a joined client also drops its host-connection event handlers. (#284)
- Funktionen: the Rolle suggestions now open on focus and on click, not only while typing (#266)
- Kräfte: the Zugführer flag no longer adds a seat on top of the vehicle's own capacity (#264)

### Security
- Harden CI workflows: `ci.yml` now runs with read-only `contents` permission and enforces
  `dotnet format` in CI; `claude.yml` only responds to `@claude` mentions from repo owners,
  members and collaborators; Dependabot now tracks the Android and acceptance-test projects'
  own `Directory.Packages.props` files in addition to the root one.
- Attachment names from a joined device can no longer escape the temp directory or smuggle in an
  executable type. A file name is reduced to its last path segment and capped at 255 bytes on the
  way into the domain (and on load, so a name already in a snapshot or file is neutralised too),
  its extension must match the declared file type, ÖFFNEN copies the bytes into a fresh private
  directory under the app's own temp root instead of the shared system temp directory, and the
  desktop launcher refuses anything that is not a regular image or PDF file inside that root. (#285)
- `JsonTrustStore` now takes its lock for reads too, closing a race where the TLS
  certificate-pin check on a join could read the trusted-thumbprint cache while another
  handshake was writing it; the trust file is also now written via a temp file plus rename, so
  a crash mid-write can no longer leave a corrupt `trust.json` behind. Joining another device's
  incident no longer has an "accept any certificate" fallback — a trust store is required, so a
  join is always TLS-pinned. (#286)
- Android: the `FileProvider` now grants access to only its `shared/` and `lagebuch/`
  subdirectories, not the whole cache directory — `import.json`, picked attachments and the
  synced-attachment cache are no longer reachable through a shared or opened URI. A malicious
  content provider's `DISPLAY_NAME` for a picked attachment can no longer escape the app's cache
  directory via `../` path traversal; it is now sanitised to a bare file name with a safe fallback. (#303)

## [0.4.1] - 2026-09-07

### Added
- Show the 25 MB per-file attachment limit in the Files view (#213)
- Create a task from an already-saved ETB entry via a row icon (#247)
- Add a Zugführer headcount to Kräfte (#233)
- Support Untergeschoss (UG) floors in CO-Messung (#235)
- Add a +5 minute snooze for the ILS reminder (#244)
- Add a Zugführer flag to vehicle master data (#248)
- Derive the Feuerwehr automatically from a single Fahrzeug pick (#231)
- Lock the brigade and call sign once a Fahrzeug is picked (#251)

### Changed
- Unify the "add entry" button placement across tabs (#236)

### Fixed
- Hide ETB system messages by default (#230)
- Keep the selected Haus after entering a ppm value in CO-Messung (#238)
- Make the apartment header field look editable in CO-Messung (#234)
- Make Truppnummer an internal, auto-assigned SCBA field (#226)
- Stop the Aufgabe alarm from clipping (#228)
- Disable HINZUFÜGEN until a Kraft row has counted personnel (#227)
- Stop bundling QuestPDF into the Android build (#252)
- Allow adding an Einsatznummer even without a Stichwort (#253)

## [0.4.0] - 2026-09-05

TLS/TOFU sync, .NET 10 & Avalonia 12 migration, host-driven Stammdaten sync,
stability and performance.

### Added
- TLS with trust-on-first-use (TOFU) and PIN rate limiting for network sync (#167, #177)
- The incident host can serve as the Stammdaten source for connected devices, with join validation and TOFU reset (#183, #191)
- Cancel a device join in progress (#194)
- Truppnummer, a 3-state Atemschutz lifecycle, and spoken Druckabfrage/Rückzugsalarm cues (#147, #149)

### Changed
- Migrated to .NET 10 and Avalonia 12 (#179)
- Sync file uploads are streamed instead of base64-embedded in JSON (#193)
- PDF attachments are merged from disk instead of loaded as byte arrays (#192)
- Vector PathIcons replace Unicode icon glyphs (#199)
- Reworked Stammdaten editor layout; fixed Fahrzeuge reordering (#201)

### Fixed
- Incident saves and file-store writes moved off the UI thread during sync (#178, #190)
- Users can reset TOFU trust from the join-error banner (#181, #186)
- Join dialog stays open across a failed join attempt (#195)
- Sidebar scrolls instead of wrapping into columns on short viewports (#151)
- Guard against confirming an empty building name in the CO-Messung protocol (#200)
- DispatcherTimerTicker subscriber list is synchronized (#202)
- Picked attachments are size-checked before being read into memory (#203)
- SystemAlarmService's temporary WAV files are cleaned up on exit (#204)
- BuildChildren disposes all its children, not just three (#206)

## [0.3.0] - 2026-08-27

### Added
- Refined Atemschutz/ILS defaults: LPA duration, 50-bar retreat pressure, second ILS interval (#80)
- Two-stage ILS Rückmeldung reminder with a spoken, cross-platform cue (#82)
- Reminder timer persists across close/reopen and crashes (#83)
- ILS-Nummer made optional; Stichwort leads the incident header (#84)
- Checkliste: Aufbau/Abbau tabs, mandatory items, colored tabs, ETB reporting (#85)
- Attach images and PDFs to an incident (#86)
- Stammdaten linked from a quick-access workspace tab (#90)
- ETB: Rufnamen suggestions on Von/An, edit an entry with full history (#91)
- Funktionen: transfer role, editable Handynummer, free-text Funktion, current-only filter (#93)
- About dialog with CodeForFire branding, license and repo link (#109)
- Strength tracked as GF/Mann/Gesamt with a correction log and master-data vehicles (#118)
- AUFGABEN task list with urgency timers, creation from ETB, and check-off (#136)
- Labels and example placeholders on every input field (#143)

### Changed
- **Breaking:** rebranded the product and solution from Feuerwehr to LageBuch (#117)
- Watermark placeholder replaced with PlaceholderText (#140)

### Fixed
- Kräfte/Dateien free-text edits commit on blur, not per keystroke (#94)
- Checkliste Abbau moved to the last tab (#95)
- Android file dialog service uses `global::` for `Android.*` references (#106)
- ILS reminder spoken cue repeats every 60s until acknowledged (#144)
- Funkrufname fields unified to AutoCompleteBox (#145)
- CO-Messung: editable headers, compact rows, layout fixes (#138)

## [0.2.0] - 2026-08-18

### Added
- Multi-device sync: share an incident on the network without Tailscale (localhost/LAN), a "connect to device" join flow, and a share PIN (#52, #55, #57, #58, #59, #60, #65)
- Android port: shared core (`Feuerwehr.App.Shared`) plus an Android app head (#54)
- Stammdaten via import/export instead of a compiled-in seed (#49)
- Complete, unified Bavarian Einsatznummer format (#50)
- Configurable timer/duration defaults in Stammdaten (#63)
- Flame app icon in the command bar, replacing the "L" badge (#51)
- Header reworked: Einsatznummer as the hero, app name shown only once (#66)

### Fixed
- Share PIN shown immediately on first share (#67)
- Network Changed events marshalled onto the UI thread (#61)

## [0.1.0] - 2026-07-24

First release (Windows + Linux prerelease).

### Added
- Initial incident (Einsatz) domain model, SQLite-backed persistence (`.fwincident` files), and PDF incident-report generation
- Avalonia desktop UI with acceptance tests and Windows/Linux release builds
- Read-only-by-default file opening with in-workspace continue-editing (#7)
- ILS reminder timer for Rückmeldung an ILS (#9)
- Einsatznummer and ILS-Nummer entry (#11)
- Atemschutzüberwachung (SCBA monitoring) module, registering Trupps as crews (#12, #34)
- ETB automatic lifecycle-transition logging, plus a System event type/filter (#19, #38)
- Funktionen list with Abschnitt, von/bis and Handynummer (#23)
- Kräfte list: brigade list, AGT count, editable status and Bemerkung (#24)
- Call-sign dropdown in the operator prompt (#39)
- Home screen: dated new-incident filenames, closed incidents marked (#42)
- In-app Stammdaten editor (#45)
- Keyboard-first entry and SCBA/close safety guards (#13)
- Dark command-console UI redesign (#10)

### Fixed
- Checklist checkbox state not persisting (#6)
- Shell aligned to a single 24px content gutter (#14)
- German direction labels in the ETB picker (#22)
- Refuse to open newer-schema incident files instead of crashing (#30)
- Flame app icon in place of the cross pattée (#37)
- AutoCompleteBox border matched to app inputs (#41)
- ILS countdown made the visual focus of the reminder bar (#44)

[Unreleased]: https://github.com/CodeForFire/lagebuch/compare/v0.10.0...HEAD
[0.10.0]: https://github.com/CodeForFire/lagebuch/compare/v0.9.2...v0.10.0
[0.9.2]: https://github.com/CodeForFire/lagebuch/compare/v0.9.1...v0.9.2
[0.9.1]: https://github.com/CodeForFire/lagebuch/compare/v0.9.0...v0.9.1
[0.9.0]: https://github.com/CodeForFire/lagebuch/compare/v0.8.1...v0.9.0
[0.8.1]: https://github.com/CodeForFire/lagebuch/compare/v0.8.0...v0.8.1
[0.8.0]: https://github.com/CodeForFire/lagebuch/compare/v0.7.1...v0.8.0
[0.7.1]: https://github.com/CodeForFire/lagebuch/compare/v0.7.0...v0.7.1
[0.7.0]: https://github.com/CodeForFire/lagebuch/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/CodeForFire/lagebuch/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/CodeForFire/lagebuch/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/CodeForFire/lagebuch/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/CodeForFire/lagebuch/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/CodeForFire/lagebuch/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/CodeForFire/lagebuch/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/CodeForFire/lagebuch/releases/tag/v0.1.0
