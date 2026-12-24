# Sharing conversion settings

Libation can export its file conversion settings to a small JSON file and import them on another machine or share them with a group, so everyone gets the same naming convention, replacement characters, audio quality and fix-up options.

## Where to find it

**Settings → Important Settings → File conversion settings**, then choose **Export conversion settings...** or **Import conversion settings...**. The buttons are available in both the Avalonia and Windows Forms apps.

Export writes `libation-conversion-settings.json` by default; you can pick any file name or folder.

## What is exported

Only settings that affect how audiobook files are named and produced:

- Naming templates: folder template, file template, chapter file template, chapter title template
- Replacement characters
- Audio download quality and codec/quality options (maximum sample rate, LAME bitrate/quality/encoder settings)
- Conversion and fix-up options: decrypt to lossy, split by chapter, minimum file duration, merge opening/end credits, strip unabridged/branding audio, use the full book description as the Comment tag, move the MP4 moov atom, cue sheets, metadata sidecar files, cover art, combined nested chapter titles, clip/bookmark downloads and format
- File timestamps (created/modified) and cover-as-folder-icon

Settings that describe **this machine, person or screen** are deliberately left out: Books and InProgress paths, Libation files location, accounts, authentication tokens, Audiobookshelf server/token/library/folder, window and grid layout, column widths, theme, logging and update checks, download concurrency/limits, import and auto-scan preferences.

## Importing

Importing replaces the conversion settings listed above and nothing else. The file is validated completely before any setting is written: malformed JSON, an unknown or missing setting, a newer format version, invalid enum values, out-of-range numbers, an invalid naming template or an invalid replacement-character table are rejected with an error, and your current settings are left untouched.

Imported settings take effect for the next book you liberate. The settings dialog refreshes the affected controls, so saving the dialog afterwards will not write over the imported values.

## File format

The file is versioned JSON:

```json
{
  "format": "Libation.ConversionSettings",
  "version": 1,
  "settings": {
    "FolderTemplate": "<title short> [<id>]",
    "FileTemplate": "<title> [<id>]",
    ...
  }
}
```

Files with a newer `version` are rejected rather than partially understood. A file exported on one operating system can be imported on another; replacement characters are used as-is, so double-check the mappings if you move between Windows and Linux/macOS.