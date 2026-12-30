# JAM Usage Analyzer

## Overview

JAM Usage Analyzer shows how much work Codex recorded on this computer. Use it to find the projects with the most new input and output, compare models and reasoning levels, and see how much work ran in subagents.

The app reads local session history without changing it. It works offline and needs no API key. It keeps usage figures and session metadata in memory while open. It does not save prompts or tool results, and it sends no session data anywhere.

## Getting Started

1. Open **JAM Usage Analyzer**. The first scan can take a few seconds.
2. The app opens in **Power View** on the **Projects** report. It shows the last seven calendar days, including today. Choose **All time** to include older activity.
3. Select a project row to see its counts in the **Inspector** and its sessions below the report. For a visual overview, choose **Chart View** at the top left.
4. Press **F5** or select the refresh button to pick up new activity. Your project stays highlighted even if it moves in the list. If it’s no longer in the report, the app selects the first available project.

When you open or refresh the app, the **Token activity** and **Sessions** tables in Power View scroll to the newest entries. Scroll up to see earlier dates.

The **palette** button near the top right opens **Color themes**. The **sun** or **moon** beside it shows the current mode. Select the sun or moon to switch between light and dark.

The examples below use fictional projects and sample counts.

![Projects sorted by estimated share with daily main and subagent token counts](docs/screenshots/projects.png)

## How to Use

### Choose a color theme

Select the **palette** to the right of the toolbar sun or moon. You’ll see **System Default** first, followed by supplied and personal themes together in alphabetical order. Each card shows a miniature Chart View with a token graph and project bars in that theme’s colors. Usage Analyzer ignores older combined libraries and leaves them untouched. You can import themes from them yourself.

1. Select the sun or moon **on a card** to preview its other version. The check mark and the message at the bottom tell you which version is applied.
2. Select the **card itself** to apply the version you see. The other paired cards follow the new mode. Cards appear in alphabetical order, so a card can move if its versions have different names.
3. Choose **Done** or press **Esc**. Usage Analyzer remembers your choice. Previews you didn’t apply end when you close the picker or change modes.

![Color themes with Apple in dark mode selected, five color samples per card and a separate preview button](docs/screenshots/themes.png)

The **toolbar sun or moon** switches between the two versions of a linked theme. A theme with only one version has a fixed Light or Dark label. In that case, the toolbar switches to the opposite built-in mode. A manual mode stays selected until you change it.

To follow your desktop again, choose **System Default** or right-click or Shift-click the toolbar sun or moon. On Windows, System Default follows your system accent color. High contrast temporarily takes priority over your choice.

With the keyboard, press **Tab** to reach a preview button and **Space** to switch its preview. With a card focused, the arrow keys, **Home** and **End** select and apply cards. **Enter** or **Space** applies the displayed version.

### Add, remove or export themes

Open **Color themes → Add/remove themes**. Each row shows one version with its ID and the file it belongs to.

- **Add themes…** opens a local JSON theme or collection from JAM Theme Builder or Usage Analyzer. The first successful import creates **User Themes.json** in your Usage Analyzer settings folder. A personal theme takes priority over a supplied theme with the same ID. Imports skip IDs you already have in your personal file and unchanged copies of supplied themes.
- **Remove…** asks you to confirm. It deletes that version from the file shown in its row. Removing a supplied theme affects everyone using this portable copy. Removing a personal version reveals any supplied version with the same ID. If the selected ID is gone, the app returns to System Default.
- **Export…** beside a row lets you save that version with **Export theme…**. For a pair, choose **Export light and dark together…** for one file or **Export light and dark separately…** for two files in a folder. Import both files to restore the link. You can also right-click a card to export the displayed version or pair.
- **Export whole collection…** saves all your themes in one JSON file. Use a new filename or an empty folder to avoid a conflict.

![Your themes showing separate light and dark rows with Add themes, Export whole collection, Export and Remove buttons](docs/screenshots/manager.png)

### Update the supplied themes

To change the supplied themes, replace **app/assets/JAM Themes.json** in the portable folder with a collection exported from JAM Theme Builder. Keep the same filename, including capital letters. Reopen **Color themes** or restart Usage Analyzer.

The replacement file determines the entire supplied list, including names and colors. Replacing it can bring back themes you removed. Your personal themes stay available even if the supplied file is missing or damaged. If both files are missing, you can still use System Default, switch between light and dark, or import themes.

To back up your personal themes, copy **User Themes.json** from the following folder after your first import.

- **Windows** — Enter `%LOCALAPPDATA%\JAM Usage Analyzer` in the File Explorer address bar.
- **Linux** — Open `~/.config/JAM Usage Analyzer` or the **JAM Usage Analyzer** folder under `$XDG_CONFIG_HOME` if you set it.

### Switch views

Use **Power View** for exact counts and **Chart View** to spot trends. Select either button at the top left or press **Ctrl+Tab**. In narrow windows, look for the table and bar chart icons. Both views use the same project, model and date filters. Switching views keeps your place in the table.

### Explore Chart View

Choose **Total tokens**, **New input + output** or **Subagent tokens** at the top. The line and the bars below it follow that choice. Point to a summary for the exact count.

![Chart View with a week of daily totals, projects ranked by token count and a ring showing the token mix](docs/screenshots/charts.png)

- The line starts with the busiest period highlighted. Point anywhere on the chart to see the count for that period. With the chart focused, use **Left** and **Right** to move between points, or **Home** and **End** to jump to the first and last points.
- Choose **Today** for hourly counts. Longer ranges show days or groups of days. The chart heading shows the size of each group.
- Use **Compare** to rank projects, models or reasoning levels. Each percentage shows that row’s share of the selected count. Select a bar for details. For a project or model, use the filter button in the details window to narrow both views.
- **Token mix** always divides the total into cached input, new input and output. The three parts add up to the total. Reasoning is already included in output.

### Read Power View

Select one of the five numbered tabs or use **Alt+1** for Projects, **Alt+2** for Models, **Alt+3** for Reasoning, **Alt+4** for Subagents and **Alt+5** for Sessions. The filters above the tabs stay in effect when you change views.

- Select a row or use the **Up** and **Down** arrow keys in the report. The Inspector and the session list follow the selection. Press **Enter**, double-click a row or select its right arrow for full details.
- Drag the divider beside the Inspector to resize it. You can also focus the divider and use **Left** or **Right**. Use the panel button at the right end of the tabs to hide or reopen it.
- **Token activity** shows the filtered period. Each bar separates main tokens from delegated tokens. Scroll through longer periods to see earlier dates. In a large window, the seven-day summary views also show daily counts by row. Select a row in that grid to inspect it.
- In **Sessions** or **Subagents**, select **Hide activity** to make more room for the report. Select **Show activity** to bring the lower panes back.

### Compare estimated project shares

**Est. share** compares each row’s new input plus output with the same total across your current selection. For example, if Field Notes accounts for 20,000 of 50,000 new input and output tokens, its estimated share is 40%.

Each new input token and each output token gets equal weight. Cached input gets zero weight in this estimate. **A 40% share does not mean the project spent 40% of your account limit.** Model costs and caching can affect actual usage. Clear the project filter to compare projects against one another again.

The three figures above the report summarize the selection. **Total tokens** includes all input and output. **New input + output** excludes cached input. **Subagent share** measures the percentage of total tokens used by delegated sessions. Hover over a summary number or a bar in the activity chart for the exact counts.

### Compare models and reasoning levels

Select **Models** to see how usage divides between models. Select a model row and choose **Filter to model**, then select **Reasoning** to compare the effort levels used with that model. Choose **All models** to clear the filter. A session can contribute to several rows if its settings changed.

![Models compared by estimated share, new input, output, reasoning and total tokens](docs/screenshots/models.png)

Select a column heading to sort by it. Select it again to reverse the order. Open a row to see its exact counts, model and effort combinations, and project folders. Cached input is already part of input, and reasoning tokens are already part of output. Adding either a second time would inflate the total.

![Project details showing input, output, reasoning and delegation figures](docs/screenshots/details.png)

### Check subagent overhead

**Subagents** groups delegated work under its parent thread when the logs identify it. The table includes only threads with subagent activity. The summary and chart still cover all selected sessions.

- **Main** and **Agents** show the two token counts.
- **Agent share** divides subagent tokens by the thread total.
- **Added** divides subagent tokens by main tokens. For 1,000 main tokens and 500 subagent tokens, the share is 33.3% and the added amount is 50%. A dash means there were no main tokens in the selection.

These figures show recorded work. They cannot tell how much work the main thread would have done on its own.

![Parent threads with their main tokens, subagent tokens and added percentages](docs/screenshots/subagents.png)

Choose **Sessions** to see main and delegated sessions separately. Open a row for the session ID, parent information when available, and the time of the first and last usage records in the selection. Dates and times use your computer’s time zone.

The lower **Sessions** list shows the work that contributed to the selected row. Select one of those sessions to open its details. **Mixed** means the model or reasoning level changed during that session. If you select a model row, the session counts cover only the work recorded under that model.

![Sessions with exact input, cached input, output and reasoning counts beside the Inspector](docs/screenshots/sessions.png)

### Check recorded account usage

Open **Data source** to see the last recorded account reading for each available time window. Check the logged time and reset time before using a reading. These figures cover the account, remain unchanged by the filters, and can be out of date. The status bar shows one recent reading when there is room. Select it to see all available readings.

### Choose a different history folder

By default, the app looks in the Codex home folder set by `CODEX_HOME`, or in `.codex` under your user folder. It reads the `.jsonl` files inside `sessions` and `archived_sessions`.

Use **Data source → Choose folder** to select a local Codex home folder or either history folder on its own. Choose **Use default** to switch back. The app returns to the default folder next time you start it.

### Save a report

Select **Export CSV**, choose a local folder, and save the file with a `.csv` extension. Power View exports the current table in its displayed order. Chart View exports the rows under **Compare** in the order of the bars. Both include exact counts, timestamps and percentages. The file omits full project paths and session IDs. Review project names and usage details before sharing the file.

## System Requirements

- A 64-bit x64 computer running Windows 10 or 11, or desktop Linux with X11 or Wayland.
- Read access to local Codex session logs that contain token counts.
- The portable build includes the .NET runtime. Linux needs desktop fonts and the usual system graphics libraries.

## Installation

1. Open the [latest JAM Usage Analyzer release](https://github.com/JramJAM/Usage-Analyzer/releases/latest). Under **Assets**, download **JAM.Usage.Analyzer-Windows** ending in **.zip** for Windows or **JAM.Usage.Analyzer-Linux** ending in **.tar.gz** for Linux. Each filename includes the release date. Skip the source code archives.
2. Extract the entire archive to a folder you can write to. Keep the launcher beside its lowercase **app** folder, which contains this guide, its pictures and the supplied themes.
3. On Windows, open **JAM Usage Analyzer.exe**. On Linux, open **JAM Usage Analyzer**. If necessary, allow it to run as a program in your file manager’s permissions settings.

No installer or administrator access is required. To update, close the app and extract the new download into a fresh folder. Your personal themes stay in your settings folder. If you changed the supplied themes and want to keep those changes, copy **app/assets/JAM Themes.json** from your previous folder into the same location in the new one.

## Troubleshooting

- **New themes are missing** — Check that **app/assets/JAM Themes.json** is a valid collection. If it’s missing or damaged, you can still use and import personal themes. Restore the file and reopen **Color themes**.

- **No session logs found** — Open **Data source**, check the folder, and choose a local Codex home or a history folder. A project’s source folder usually contains no Codex logs.
- **No usage in this selection** — Choose **All time**, **All projects** and **All models**. Some logs have no token records. Refresh after Codex finishes a turn.
- **Missing or skipped data** — Check the scan counts under **Data source**. Unreadable files, linked folders, incomplete records and missing history can affect results. Refresh after a file finishes writing.
- **Unknown, Unassigned or Projectless** — A model or effort label may be missing. A session without a working folder is unassigned. Temporary Codex work folders are grouped under Projectless. Open a row to distinguish projects that share a folder name.
- **Missing panels** — In a short window, select **Show activity**. In a narrow window the Inspector opens over the report. Press **Esc** to dismiss it. The **Data source** button still gives you account readings when the status bar has too little room.
- **Totals differ from Codex** — The report covers local logs and the selected dates. Other computers, missing sessions and an older account reading can all affect the comparison.
