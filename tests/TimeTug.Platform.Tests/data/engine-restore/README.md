# What the engine leaves in the data folder

`scripts/vm/upgrade-fixtures` (an older engine's synthetic data folder, no real account or calendar content) after one start
and stop of `TimeTug.Engine` 2.1.10 with the test clock at 2027-01-15T08:00:00.123Z and the zone Europe/Zurich
(`EngineContractTests.An_older_data_folder_is_restored_and_written_back_byte_for_byte`). 2.1.10 writes the takeover ledger
back compactly (Swift reference-epoch seconds kept) and drops the expired dedup verdict; `accounts.json` and
`sync-state.json` are untouched. Any later engine must leave exactly these bytes: a difference is a persisted-format change.
