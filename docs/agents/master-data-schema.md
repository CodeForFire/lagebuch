# Changing the Stammdaten schema

[AGENTS.md › Master-data example file](../../AGENTS.md#master-data-example-file)
points here. Read this before `MasterDataSet` or `MasterDataJson` gains, loses
or renames a field.

`docs/master-data.example.json` is documented (README.md) as the full
Stammdaten schema reference. Whenever `MasterDataSet` or `MasterDataJson`
in `src/LageBuch.Persistence/MasterData/MasterDataSet.cs` gains, loses, or
renames a top-level field, update `docs/master-data.example.json` in the
same PR so it stays a complete, accurate example of every category.

A new field also goes into `tests/Fixtures/stammdaten-vollstaendig.json`, with
a value other than its default. That fictional file is what the import/export
round-trip tests compare against byte for byte: the JSON, the store, the
editor's view model and the rendered editor (#897). A field left at its
default would let a leg that drops it pass, so a guard in
`LageBuch.Persistence.Tests/MasterDataRoundTripTests` fails until the fixture
covers it. Unlike `docs/master-data.example.json`, the fixture is written in
exactly the form `MasterDataJson.Serialize` produces.
