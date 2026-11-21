# Aero theme

This folder holds the Aero theme for Avalonia by Splitwirez, from https://github.com/Splitwirez/avalonia-aero-theme, under the MIT license in `LICENSE`.

Changes for DC++ Avalonia:

- The namespaces are `DcAvalonia.App.Themes.Aero` and the resource paths point to this folder.
- The theme uses the Inter font that the app already ships, so the font files of the original are left out.
- The original included control themes from a placeholder copy of the Fluent theme. Those lines are removed, since the Fluent theme inside `AeroTheme` supplies the same controls in Avalonia 12.
- Templates and properties were updated where Avalonia 12 differs from Avalonia 11.
