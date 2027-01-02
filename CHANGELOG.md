# Changelog

All notable functional and security changes are recorded in this file. Release
notes on GitHub releases, when published, repeat the relevant entries.

## Changelog

### Unreleased

- The first Microsoft Store release is not published yet. The app is in active
  development on the Rust engine.
- TimeTug asks once whether it may share anonymous summaries and crash reports.
  Both are off until you turn them on, and Settings > Privacy shows, exports and
  deletes what is kept on the PC.
- Build, packaging and release checks now cover the Store and Direct flavours,
  the development dry run, and the engine licence notices.
- Added security and contribution policies, including dependency and static
  analysis policies.
- Removed Pillow from the icon generator, which clears its advisory
  (GHSA-rr9w-vmjp-9cg9). The script now needs only Python and `rsvg-convert`.
