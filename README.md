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

Select the **palette** just left of the sun or moon. Use the light or dark button on a card to preview the other version. Select the card to apply it immediately, then choose **Done**. Usage Analyzer remembers your selection.

![Color themes showing the Strawberry dark theme selected, preview buttons and Add/remove themes](docs/screenshots/themes.png)

- **Switch versions** with the sun or moon on the main toolbar. If a theme has no matching partner, this switches to the built-in light or dark mode.
- **Share themes with JAM Theme Builder** using **Add/remove themes**. Choose **Add themes…** to import a local JSON theme or collection. Existing IDs are skipped. Adding or removing a theme changes the library for both apps. Your original import file stays unchanged. Each app remembers its own selection.
- **Refresh the list** by reopening Color themes after changing the library in Theme Builder.
- **Follow your desktop** by selecting **System Default** or by right-clicking or Shift-clicking the toolbar sun or moon. The built-in modes also resume following your desktop when the two modes match. On Windows, System Default uses your system accent color. A contrast theme temporarily takes priority over your selection.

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

Use the portable folder for your operating system. Keep the launcher and its lowercase `app` folder together.

- On Windows, open **JAM Usage Analyzer.exe**.
- On Linux, open **JAM Usage Analyzer**. If necessary, allow the file to run as a program in your file manager’s permissions settings.

No installer or administrator access is required. The source repository has no published download yet.

## Troubleshooting

- **No session logs found** — Open **Data source**, check the folder, and choose a local Codex home or a history folder. A project’s source folder usually contains no Codex logs.
- **No usage in this selection** — Choose **All time**, **All projects** and **All models**. Some logs have no token records. Refresh after Codex finishes a turn.
- **Missing or skipped data** — Check the scan counts under **Data source**. Unreadable files, linked folders, incomplete records and missing history can affect results. Refresh after a file finishes writing.
- **Unknown, Unassigned or Projectless** — A model or effort label may be missing. A session without a working folder is unassigned. Temporary Codex work folders are grouped under Projectless. Open a row to distinguish projects that share a folder name.
- **Missing panels** — In a short window, select **Show activity**. In a narrow window the Inspector opens over the report. Press **Esc** to dismiss it. The **Data source** button still gives you account readings when the status bar has too little room.
- **Totals differ from Codex** — The report covers local logs and the selected dates. Other computers, missing sessions and an older account reading can all affect the comparison.
