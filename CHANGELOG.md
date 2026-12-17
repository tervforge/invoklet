# Changelog

Notable changes in each Invoklet release. Downloads are on the
[releases page](https://github.com/tervforge/invoklet/releases).

## [Unreleased]

### Added

- Press Enter inside a C# string to split it across lines. Editor clues such as `` //clue: `lang=json` ``
  highlight SQL, XML, HTML, and JSON inside strings.
- The editor highlights `TODO` and its description in code comments. C# comment completion suggests `TODO:`,
  the `clue:` marker and its `lang` and `sql` parts.
- Code pasted into a `.inv` script moves the `using` (Visual Basic: `Imports`) lines it starts with into the
  script's namespaces.
- A script that finishes while Invoklet is minimized or in the background is announced by the system: a
  notification with the script's name and result on macOS and Linux, a flashing taskbar button on Windows.

### Changed

- The Results tab uses HTML Renderer 0.11.8-preview.2.
- Updated YamlDotNet to 18.1.2 to address CVE-2026-142212.
- Avalonia 12.2.2 and newer releases of the libraries Invoklet ships with (Markdig, ICSharpCode.Decompiler,
  .NET 10.0.16 servicing packages).
- Syntax highlighting uses TextMateSharp 3, which matches grammars in managed code instead of the native Oniguruma
  library: highlighting is several times faster, and multi-line XML comments are colored as comments throughout.
- Plugin contract packages 1.4.0 let a connection's client add files of its own to the assembly kept between builds:
  database and OpenAPI connections use it to name their generated types after the connection
  (`InvokletDatabases.Shop.Database.Customer`), so a type written out in a script keeps its name when the tables or the
  API change.

### Fixed

- *Break on unhandled exceptions* no longer pauses the debugger on an exception that leaves an `async` method when
  the script catches it further up.
- C# completion offers local variables while editing arguments and lambdas inside fluent call chains.
- The Markdown preview of a long document with many code blocks scrolls smoothly again, also side by side with the
  editor: scrolling no longer slows down as the document grows.
- A click on the chevron of an object in the debugger's value tip opens its members again.

## [0.15.3] — 2026-12-15

### Fixed

- In the Scripts, Samples and Connections trees, one click anywhere on a folder's row, its arrow included, opens or
  folds it, as in VS Code; a click on a sample's arrow no longer cancels itself, and the pointer stays an arrow over
  the trees.
- C# IntelliSense keeps diagnostics when another editor request updates the document during background analysis.

## [0.15.2] — 2026-12-15

### Added

- The `invoklet` command-line runner is on the releases page: `Invoklet-Cli-<platform>.zip` for Windows, Linux and
  macOS. The runner requires the .NET 11 SDK.
- After `break` or `continue`, completion offers the labels of the loops around the caret (C# 15).

### Changed

- The Samples panel groups the samples by language, C# and Visual Basic, and the sample scripts now live in the
  `samples` folder of the repository.

### Fixed

- C# expressions inside interpolated strings use the same syntax colors as ordinary code.
- C# code blocks in the Markdown preview and in Results color the C# 15 `union` and `closed` keywords like the editor.
- Static member completion (such as `Util.`) works before a variable declaration on the next line.
- Typing `.` after a lambda parameter that is the whole lambda body, as in `ToDictionary(x => x)`, keeps `x`
  instead of replacing it with another name from the completion list.
- Typing `<` after a generic type, as in `new List<`, offers the types to pass again, next to the list of its
  type parameters.
- Tab reaches the headers of the open tabs again after the tab it last stopped on was closed: it used to stay
  on the edge of the side panel.
- The `.deb` package starts Invoklet from the applications menu, lists the system libraries it needs so
  `apt` installs them, and installs its files readable for every user.
- In Results, the title bars of tables nested in a table are all the same blue again: in every second row
  they used to take the row's background.

## [0.15.1] — 2026-12-10

Invoklet moves to .NET 11, adds C# 15 support and brings new completion and refactoring tools
to the editor. Preferences now surfaces available plugin updates directly in the list.

### Added

- Scripts can target .NET 11 and use C# 15 when the .NET 11 SDK is installed; the built-in C# compiler
  is updated to Roslyn 5.12.
- The setup wizard installs the latest release of .NET 11 instead of .NET 10, and never a preview.
- `Dump()` of a C# 15 union shows the case it holds.
- The editor highlights and completes the C# 15 `union` and `closed` keywords.
- C# 15 samples in a new **C# 15** folder of **Samples**: unions, closed hierarchies, and labeled `break`,
  collection expression arguments and extension indexers.
- Samples for C# 9 to C# 14, one **Samples** folder per version, each targeting the first .NET whose C# has
  those features.
- The C# hover tooltip says more: what kind of symbol it is and a constant's value (`(local constant) int Max = 5`),
  the number of overloads, whether a value may be null at that point, captured variables and anonymous types.
- Parameter info also appears in indexers (`list[`), attributes, `base(`/`this(` constructor calls and the base type
  of a primary constructor.
- With inlay hints on, a literal, `null` or `default` argument shows the name of its parameter (`width: 3`).
- After a refactoring that makes up a name, such as **Introduce local**, the rename box opens on it.
- With code selected, the lightbulb offers what applies to the selection: **Extract method**, and on selected fields
  **Generate constructor** and **Generate Equals and GetHashCode**.
- Parameter info shows the type parameters while typing type arguments (`Dictionary<string, `).
- After a dot, completion offers extension methods of namespaces not imported yet (`ToImmutableArray`) and adds the
  using when one is accepted.
- Postfix templates after a dot: `items.foreach`, `.var`, `.if`, `.not`, `.notnull`, `.return`, `.await` and more
  wrap the expression already written.
- **Surround With** (Ctrl+Alt+J, Cmd+Alt+J on macOS, or the editor's context menu) puts the selected lines inside
  `if`, `while`, `foreach`, `try`/`catch`, `using`, `lock` and more, in C# and Visual Basic.
- On a C# parameter the lightbulb offers **Move parameter left/right** and **Remove parameter**, which change every
  call in the script to match.
- Rename (F2) asks for the new name in a box right over the name instead of a dialog.
- Plugin contract packages 1.3.0 let a language plugin give hover details, rename what a refactoring names, offer
  refactorings for a selection and replace text before the caret on completion. They target .NET 10
  and .NET 11.

### Changed

- Completion ranks a CamelHumps match (`sbu` for `StringBuilder`) above a name that merely contains the letters,
  and among equal matches prefers the name accepted most recently.
- `Dump()` of a list whose items are of different types shows each item with its own members, instead of
  the first item's columns with an error for every other type.
- Invoklet runs on .NET 11. Plugins built for .NET 10 keep working.
- **Preferences → Plugins** checks the plugin feed by itself when the page opens and on **Refresh**, with a progress
  bar while it checks, installs or updates. An installed plugin with a newer version in the feed has an **Update**
  button on its own row, plugins that are not installed are listed after the installed ones, a search box filters
  both lists, and the page's buttons are icons with tooltips.

## [0.14.3] — 2026-12-09

### Fixed

- On macOS and Linux, New File in two windows at the same moment can no longer replace the file the other
  window just created.
- A run started right after stopping another one reports the step that failed, such as package restore,
  instead of a general "Compilation failed" when the stopped run reports late.

## [0.14.2] — 2026-12-07

### Changed

- Release plugin contract packages 1.2.0 so language plugins can respond to changes in script
  arguments in the editor.

## [0.14.1] — 2026-12-04

### Changed

- Keep Results responsive as scripts add tables or other output to a long page. When possible,
  Invoklet lays out only the new output.
- Make large Results smoother to scroll and reduce the memory they use.
- Use all CPU cores for garbage collection to reduce pauses during memory-intensive runs.
- Limit the amount of HTML retained by Results and show a notice when output is omitted.
- Release Results memory when closing a tab or clearing the previous output.
- Release cached text and embedded fonts when Results pages are replaced or closed.

### Fixed

- Select text in long Results without pauses: selecting no longer lays out the whole page again, and output
  that arrives afterwards is still added on its own.
- Keep Results responsive while a script writes a lot of output quickly: new output is laid out in small
  parts with input handled in between, and output that cannot be added on its own no longer stays half added.

## [0.14.0] — 2026-12-02

Manage plugin updates and rollbacks in Preferences. This release also reduces the memory used
by large Results and keeps the run indicator responsive during build preparation.

### Added

- Create a new SQLite database file directly from the Connections window with a supporting SQLite plugin.
- Update installed plugins from the feed in Preferences. Invoklet checks compatibility and
  dependencies, asks for approval again, and applies the selected version and enabled state
  on restart. Installed dependencies with a newer compatible version in the feed are updated
  in the same approval.
- Restore the previous approved plugin version from Preferences after an update. Subsequent
  failed updates keep the earlier working approval available for restoration.

### Fixed

- Show the primary compiler-error fix, including missing imports, before refactorings in the
  lightbulb menu. Keep the full diagnostic available as a tooltip.
- Use the active interface theme for the background of plugin confirmation dialogs.
- Check the running script version before granting Secret Store access, including when preparing a connection schema.
- Keep concurrent script writes from replacing a secret without permission.
- Preserve the installed debugger when an update fails, and use a new file name when another instance creates a script at the same time.
- Open HTTP and HTTPS links from Markdown preview. Local anchors still navigate inside the preview.
- Keep plugin inventory and verification work off the interface thread.
- Offer the stable release to users of a preview of the same version.
- Explain that a plugin needs a newer Invoklet when it fails to load because it uses an API this version lacks.
- Keep the run indicator responsive while generating connection code or disassembling a large build.
- Keep Results more responsive while displaying large tables or many lines of script output.
- Reduce memory used by large Results, including output in tabs that have not been opened.
- Keep the editor responsive while Results prepares newly appended tables.
- Declare the Fontconfig dependency in the Debian package so Results can render on a minimal install.

### Changed

- Render the Results pane with TervForge.HtmlRenderer.Avalonia.

## [0.13.0] — 2026-11-23

Install connectors and themes on demand from **Preferences → Plugins**. If an existing script
uses a connector, install that connector and its dependencies before running the script.

### Added

- `Util.Code(...).Dump()` displays C#, SQL, JSON, XML, and plain text as code blocks with a copy action.
- Added `--plugins-dev <directory>` for plugin development, with a visible warning when enabled.
- Added a Plugins page in Preferences for startup diagnostics and changes that require a restart.
- Added interface theme packages and VS Code TextMate themes to Preferences → Appearance.
- Added theme package installation, removal, enable/disable controls, and content verification status to Preferences → Plugins.
- Grouped the light and dark palettes of VS Code, Rider, and VS 2022 into one plugin per theme family.
- Added standard .NET packing for theme NuGet packages and local installation of theme `.nupkg` files.
- VS Code, Rider, and VS 2022 themes are available from the Invoklet plugins repository.
- Install and remove third-party connector packages in Preferences → Plugins with explicit approval before code runs.
- Disable dependent plugins when their dependency is disabled in Preferences.
- Show a "Content changed" state in Preferences → Plugins when installed plugin files no longer match their approval, and block removal of a plugin that other installed plugins depend on, naming them.
- Install plugins in Preferences → Plugins from NuGet packages (`.nupkg`) with the **Install package…** button.
- List the plugins of the public Invoklet plugin feed (no sign-in) in Preferences → Plugins → Available plugins and install the newest version that works with this Invoklet, through the same review and approval as a package file.
- When installing from the plugin feed, offer missing dependencies and ask for approval of each package before installing.
- The plugin feed accepts package IDs with a publisher prefix, such as `tervforge.invoklet.connector.postgres` for the `invoklet.connector.postgres` plugin.
- Avoid loading plugins for CLI help and version commands, enforce archive size limits during extraction, and preserve successful removal if staging cleanup fails.

### Fixed

- Show when a saved interface theme is unavailable while keeping it selected in settings.
- Loaded plugin dependencies when the plugin folder is reached through a symbolic link, such as `/var` on macOS or `/home` on some Linux systems.

- Asked for Secret Store access again after an externally changed script is reloaded and saved.
- Rejected malformed Windows stream paths in Path Store while accepting valid NTFS streams.
- Cancelled Rename Symbol if the script changes before the edit can be applied.
- Passed PostgreSQL and SQL Server connection strings to the script at startup without embedding their values in the generated assembly.
- Passed HTTP and OpenAPI header values and gRPC metadata values through the same startup channel.
- Kept connection schema refreshes visible and prevented an older read from replacing a newer result after a credential change.
- Rejected new wildcard patterns in Windows Path Store entries while allowing older entries to be repaired.
- Kept parallel `Util.GetPath` calls from receiving each other's responses and rejected duplicate names in `paths.json`.
- Kept concurrent secret reads from restoring old values after an update or removal.
- Scoped unsaved-script secret permissions to one run and required a new permission after external edits.
- Preserved unrelated files when cleaning up interrupted store writes and rejected duplicate secret names in JSON.
- Accepted extended Windows paths with forward slashes and rejected invalid Windows path characters.
- Prioritized C# import fixes over type generation and refreshed analysis after imports.
- Kept member completion scoped to the receiver, including queries against generated connections.
- Kept editor suggestions open while dragging their scrollbar.
- Discarded pending completion results after moving the caret or editing their context.
- Counted distinct diagnostics when deciding whether to show Fix All in the lightbulb menu.
- Applied Fix All to Roslyn analyzer diagnostics in the selected method, class, or script.
- Applied accessibility style changes to live Roslyn diagnostics and refreshed analysis on existing code.
- Rejected stale code actions after a context change and showed when a script change cancelled Fix All.
- Refreshed lightbulb actions when references or other analysis context changed without an edit.
- Applied script warning suppression from the start of the script and hid suppression for compiler errors.

### Changed

- C# accessibility diagnostics now honor the configured style. With the default `omit_if_default`, IDE0040 suggests removing redundant access modifiers.
- The HTTP, gRPC, SQLite, PostgreSQL and SQL Server connectors are installed separately as NuGet plugins through Preferences → Plugins. The installer also accepts shared library packages and packages up to 256 MB.

## [0.12.2] — 2026-11-10

### Added

- C# settings now control the Roslyn accessibility-modifier style, including whether accessibility
  modifiers are always required, omitted, or required only for non-interface members.

### Changed

- The Roslyn lightbulb menu now keeps diagnostic actions within two levels and shows clear,
  icon-supported actions for fixes, refactorings, and suppressions.
- Refactorings and conversions are grouped together, with separators only inside their related
  groups.

## [0.12.1] — 2026-11-09

### Added

- Connection fields can insert a value from the local secret store through the context menu.

### Changed

- Updated the Avalonia UI libraries to 12.1.6.
- The Roslyn lightbulb menu groups fixes by scope and offers Fix All and suppression actions.
- New scripts no longer receive an automatic Markdown title based on the file name.

## [0.12.0] — 2026-11-07

### Added

- Path Store (Tools → Path Store): named paths on this machine, such as a workspace or a data folder, that a script
  reads with `Util.GetPath("name")` instead of keeping the path in the script. Works from the window and the command line.

## [0.11.9] — 2026-11-07

### Added

- Two Visual Basic samples under Getting started: a quick start and a program.

### Fixed

- The close button of a tab closes it again.

## [0.11.8] — 2026-11-07

### Changed

- The results use the same kind of code font as the editor, instead of Courier New on macOS and Linux.
- Copying a string from the results copies its value, without the quotes shown around it, and the cells of a
  table are separated by tabs, so they stay in their columns when pasted into a spreadsheet.
- The arrow and the menu of each table in the results can be reached with Tab and used with Enter or Space.
- Text in the results is drawn evenly: long lines wrap between words, and only a token too long for a line is broken.

### Fixed

- A script that finishes on its own when stopped no longer loses the last lines it prints on the way out.
- A dialog opened from a tab in a window of its own appears over that window, not over the main one.
- Selecting text in the results starts where the button went down, takes the letter it starts on, and can
  start or end in the empty part of the panel. Pressing on selected text starts a new selection instead of
  dragging it. New output from a running script no longer takes the selection away or scrolls from it.

## [0.11.7] — 2026-11-07

### Added

- Invoklet checks the public GitHub release metadata once a day after startup and shows a quiet
  notification when a newer version is available. It does not download or install updates.
- The first row of each table and object in the results has its type, an arrow to fold it and a menu with Export to
  CSV. Objects inside a table start folded and open in place; the CSV holds what is folded. The gear menu of
  the results can stop keeping the last output on disk for after a restart.
- `x.Dump()` is no longer headed "x" by default; the gear menu of the results can turn that back on. A heading
  passed to `Dump` always shows. A collection is titled `String[2]` or `List<Int32> (2 items)`.
- A tab that is not chosen shows its state where the chosen tab has its close button: idle (a grey dot),
  unsaved, running, debugging, paused or failed. Its tooltip names the state.
- The code editor marks errors, warnings, breakpoints and the current debug line beside the scroll bar.
  Click a mark to go to its line.

### Changed

- A script that creates a secret or receives approval to replace or remove one keeps read/write
  access until its file is changed outside Invoklet, so repeated runs no longer show the same prompt.
- Scroll bars have a short translucent thumb everywhere, without arrows, and lie over the content.
- The underlines of errors, warnings and information, and the lightbulb of a quick fix, take softer colours
  from the theme.

## [0.11.6] — 2026-11-06

### Changed

- A script with a PostgreSQL, SQL Server, SQLite or OpenAPI connection runs faster after an edit: the
  database's context or the API's client is compiled once, when its schema is read, instead of with
  every change to the script. Schemas read by an earlier version are read again on the next run.
- The `invoklet` command keeps each script's build between runs, as the window does, so an unchanged
  script is not compiled again. A script already running in another terminal is built in a temporary
  folder.
- A run tells what takes the time before the script starts: which connections' schemas are read and
  which NuGet package is checked, downloaded or installed, with the time counting up beside it. The
  `invoklet` command prints the same in a terminal, on standard error.
- The SDK list offers .NET 6 to .NET 10: a newer SDK, a preview included, needs a newer C#
  compiler than the one Invoklet is built with. A script whose `targetSdk` isn't in the list says
  *not available* instead of *not installed*.
- The setup asks before it installs, naming the version of the .NET SDK or netcoredbg and the
  folder it goes to, and installs that version.
- With *Dotnet path* empty, Invoklet finds `dotnet` itself each time: on `PATH`, where .NET was
  installed to, in the usual folders of each system (Ubuntu's and Fedora's packages, Homebrew, snap
  included), and in `~/.dotnet` last.
- Without a debugger, the bug button is hidden, **Run → Debug Mode** is unavailable, breakpoints
  can't be set, and Run runs the script normally. Everything comes back once netcoredbg is set up.
- Switching a script with a database connection to another .NET version switches its EF Core
  package to the release for that version (EF Core 8 on .NET 8), unless you chose the version.

### Fixed

- `Include`, `AsNoTracking`, `ToListAsync` and the other EF Core extensions work on the tables of a
  database connection without `using Microsoft.EntityFrameworkCore;` in the script, in completion too.
- Go to Definition (F12) on a typed script argument opens the code generated for the arguments, as it
  does for a connection's classes.
- Choosing **pgpass file** for a PostgreSQL connection fills in the usual file of your system
  (`~/.pgpass`, or `~\AppData\Roaming\postgresql\pgpass.conf` on Windows), and `~` in that field now
  means the home folder of whoever runs the script. Before, `~` was passed to the server's driver as
  it was written and the file wasn't found.
- Old builds of a connection's schema no longer pile up in a script's build folder.
- Invoklet no longer keeps the first `dotnet` it found in its settings: a .NET installed later
  in the usual place is used, and a path stored that way is cleared.
- Highlighting the occurrences of a symbol no longer logs an error when the caret is past the end
  of the text, after characters were deleted.
- Tabs can be reordered by dragging: the tab follows the pointer anywhere over the window, a mark
  shows where it will go, and the strip scrolls near its ends. The order is kept for the next start.
  The **+** button follows the last tab, the list of all tabs stays at the right edge, where tabs no
  longer slide under the buttons, and the strip's scroll bar is a thin line under the tabs.
- A tab can be moved to a window of its own: drop it well below the strip or outside the window, or
  use **Move to New Window** in its context menu. The window shows one tab without the tab strip; closing it returns the tab to the main window.
- Typing a value into an argument set no longer takes the focus off the field after each key.
- The compiler's warnings are no longer added to the Results: the editor already underlines them.
  The `invoklet` command still writes them to standard error, and `--quiet` (`-q`) leaves them out.
- **Always Allow** for the secrets holds for the file as you allowed and saved it: a script another
  program changed (a new download, a copy put in its place) is asked about again.
- A script allowed to use the secrets asks before it replaces or removes a secret already in the
  store (`Util.SetSecret`).
- The warning about a secret written to the output also covers a connection string with a
  `${secret:…}` in it, `Console.Error`, `Debug.Write*` and `Trace.Write*`.
- Messages about a file that couldn't be saved, opened, moved or deleted name the file once, say why
  in plain words and show its folder on a line of its own, instead of repeating the whole path; the
  confirmation for adding a connection lists its NuGet packages one to a line.

## [0.11.5] — 2026-11-05

This release improves how scripts access secrets, adds dedicated database sign-in fields, and
fixes macOS window controls and Results shortcuts.

**Script compatibility:** Update any `#if Invoklet` checks to `#if INVOKLET`.

### Changed

- `Util.SetSecret` takes a `string?` value: `Util.SetSecret(name, null)` removes the secret from the
  Secret Store instead of throwing.
- A debug session starts the script itself and attaches the debugger to it, so `Util.ReadLine`,
  `Util.GetPassword`, `Util.SetSecret` and the question for a missing secret in `Util.GetSecret` work while
  debugging, as in a normal run. Debug mode is on by default, so before this `Util.SetSecret` failed
  with an `InvalidOperationException` on an ordinary Run.
- `Util.GetSecret` asks Invoklet or the command-line runner for the named value without passing
  the Secret Store's key to the script. If no value is supplied for a missing secret, the script
  gets a missing-secret error.
- The command-line runner answers `Util.ReadLine`, `Util.GetPassword` and the question for a missing
  secret in the terminal: the prompt on standard error, the answer from standard input. It saves
  `Util.SetSecret` and the answered secrets in the same Secret Store as the window.
- The first time a script reads or saves a secret, Invoklet asks whether it may: Don't Allow, Allow
  Once (until Invoklet closes) or Always Allow (remembered for the file). The Secret Store window
  lists the scripts always allowed, each with Revoke; stopping the script closes the question.
- The editor warns when a secret from `Util.GetSecret` is written to the output by `.Dump()` or
  `Console.Write`, and offers to remove just that `.Dump()` call or the output line.
- The Connections window edits a PostgreSQL or SQL Server connection string through a field per setting
  (host, port, database, user, password with a secret), above the whole string, which keeps every
  other setting as written. **Sign in with** chooses the way of signing in (PostgreSQL: password, pgpass
  file, Kerberos; SQL Server: login, Windows, Microsoft Entra ID) and shows only its fields. A new
  connection starts with the server's defaults (`postgres` on localhost:5432, `master` as `sa`).

### Fixed

- On macOS, Cmd+C and Cmd+A copy and select the results again: the menu bar took the keys and its Edit
  commands acted only on the editor and text fields.
- Escape closes the Preferences window, as it does every other dialog.
- On macOS the green window button enters and leaves full screen (with Option it zooms), as on every
  Mac window; it used to zoom only, so a window in full screen was zoomed by it instead of coming back.
  A double click on the title bar zooms and leaves a full-screen window alone.
- On macOS the ×, − and zoom glyphs of the window buttons are in the middle of their dots; they sat half
  a pixel to the left and up.
- A right click (Control-click on macOS) in the results no longer clears the selection, so its context
  menu can copy it.

## [0.11.4] — 2026-11-05

### Changed

- The search in Preferences also looks inside each page: the settings' names and descriptions, their
  tooltips, the choices of their lists, the values in their fields and the keys of the key bindings.
  It opens the first page that has a match and highlights the words it matched there and in the list
  of pages.
- Invoklet logs only fatal errors by default (its own crashes and a start that failed); more can
  be turned on in Preferences → Logging. A level saved before keeps its value.
- Inlay hints (the inferred type next to `var` and `foreach` variables) are off by default; turn them
  on in Preferences → Languages → .NET → C#. A setting saved before keeps its value.
- At startup the window is shown once the scripts folder, the restored tabs and the connections
  are loaded, and the splash says which of them it is waiting for; if the workspace can't open
  after the setup wizard, an error window says so instead of the wizard seeming to do nothing.
- Copies of Invoklet distributed through an application store (Apple App Store, Mac App Store,
  Microsoft Store) are licensed under the MPL-2.0, with their icon and other resources
  (`APP-STORE-EXCEPTION.txt`); the source code and every other download stay GPL-3.0.

### Added

- Double-clicking a gRPC service, method or generated file in the Connections window opens its
  generated code in Assembly Explorer.

### Fixed

- A run that failed right after a stopped one could name the stopped run's stage in its status
  (such as "Package restore failed" for a compile error).
- The editor's errors and highlighting could stay missing for the last edit until the next keystroke
  when it came just as the script's packages or connections were updated.
- A divider between panels no longer stays highlighted after it was dragged with the mouse; it is
  highlighted while the pointer is over it, for as long as it is dragged, and when it is reached
  with the keyboard.
- The application icon on Windows (title bar, taskbar, Start menu) is no longer cut at its edges.
- Go to Definition into Assembly Explorer scrolls to the symbol; a long page used to open at its top
  with only the caret on the right line. In a connection's generated code the caret is on the
  declaration, not on the line below it.
- Refresh on a gRPC connection reads the server's contract again; it used to reuse the files
  it had read earlier when the address and metadata were the same.
- Invoklet now finds .NET SDKs installed in the standard locations on Windows, macOS and Linux,
  even when the `dotnet` command is not on `PATH`.

## [0.11.3] — 2026-11-03

### Fixed

- Renaming a symbol to a name that already exists in its scope is refused with a message,
  instead of silently merging the two or leaving the script broken.
- Compiler warnings are shown in their own block in the results, not as if the script had
  printed them.
- Lines added with `DumpContainer.AppendContent` stay separate lines instead of running together,
  and none is lost when they arrive from several threads, such as a process's output and
  error handlers.
- A `.Dump()` result is no longer followed by its raw encoded text when the script also
  writes to the error stream at the same time.

## [0.11.2] — 2026-11-02

This release improves the safety of saving scripts, database updates and session recovery,
and fixes tab switching, saved results, IntelliSense and command-line error handling.

### Fixed

- Saving a script writes a temporary file before replacing the original, so a failed write
  leaves the original intact and the tab unsaved. Existing permissions and symbolic links
  are preserved; temporary files are readable only by their owner on macOS and Linux.
- Session recovery waits for saves that begin while newly opened editors are becoming ready,
  including Save As, before taking a snapshot.
- Database connections preserve concurrency tokens such as SQL Server rowversion: saving a row
  changed by another client raises a concurrency error instead of silently overwriting it.
- Database foreign keys on unique columns generate one-to-one navigation properties instead
  of collections.
- Build-cache updates coordinate between running Invoklet instances without writing an
  unlocked shared index. Linux scripts whose names differ only in case use separate folders.
- Saved results follow the shared build-cache folder when another instance registered it
  while the index was busy, including when a tab releases its content.
- Switching tabs writes and reads released content off the UI thread. Edits and selections
  made during a pending release keep their current content.
- Saved output is written in order in the background, so older writes cannot replace newer
  results. Closing waits for queued writes after Save All and Save As, with a bounded timeout.
- An older IntelliSense context request no longer replaces part of a newer request.
  Referenced libraries rebuilt at the same path are reread when their file stamp changes.
- Null settings groups use their defaults instead of preventing startup. An unreadable
  settings file is kept as settings.json.bad before defaults are saved.
- Folder links leading back into the current traversal or above the scripts root are listed
  without recursively walking the same folders again.
- The command-line runner returns 130 for Ctrl+C during preparation as well as execution.
  File access failures are reported as messages with exit code 2, or 1 for convert.

## [0.11.1] — 2026-11-02

This release adds PostgreSQL and SQL Server connections, exports a table of the results as CSV, lets you drag the heights of the sidebar sections, and
closes six security gaps around secrets, downloads and connections.

**Changed behaviour:** SQLite connections now name their sets and rows as Entity Framework Core does (`order_items` is `OrderItems`, a table `log` is
`Logs`). A script that uses a set by its old name must be changed to the new one.

### Added

- PostgreSQL and SQL Server connections: one connection string (with `${secret:…}` for the password) and an optional schema. The script gets an
  Entity Framework Core context with a set per table and view, rows with typed columns, keys and navigation properties for foreign keys, and
  Tools → Connections browses the tables, columns and keys. The database is read with Entity Framework Core's own reverse engineering, and each
  provider is a library of its own.
  A PostgreSQL connection can leave the password out and use the pgpass file; a SQL Server one can use `Integrated Security=true`. The form says
  so, and a failed sign-in names the pgpass line looked for or the Kerberos ticket needed.
- A "…" button in the header of the last column of every table in the results opens a menu with **Export to CSV...**, which saves that table as a CSV file (UTF-8 with a byte order mark,
  so Excel reads it right). "Save results as HTML..." moved from the output settings to the context menu of the results panel.
- The heights of the sections of the sidebar (Connections, Scripts, Samples) can be changed by dragging the line between two open sections, and are
  kept between launches.

### Changed

- SQLite connections are read with Entity Framework Core's reverse engineering too, as PostgreSQL and SQL Server are, so the sets, rows and navigation
  properties of a database are named as EF Core names them (`order_items` is `OrderItems`, a table `log` is `Logs`): a script that uses a set by its old name
  needs the new one.

### Fixed

- The Secret Store's key is given only to a script that can ask for secrets. It used to stay in Invoklet's environment after the first such run, so
  every program started later, scripts that never mention a secret among them, inherited it.
- On macOS and Linux Invoklet's NuGet configuration, which keeps the password of a package source in clear text, is readable by its owner only.
- The first-run setup downloads into a folder of its own instead of fixed names in the shared temp folder, and a failed netcoredbg update keeps the
  debugger that was installed.
- Opening a script no longer reads the schema of a connection that uses `${secret:…}` or `${env:…}`, so a file from elsewhere cannot make Invoklet send
  a secret to the server it names merely by being opened. Run the script, or press Refresh in the Connections window, to read it.
- The Test button and the OpenAPI schema read no longer follow a redirect, which would have sent a connection's headers, a secret among them, to
  whatever host the server named.
- A script's saved output (`run-output.json`) is readable by its owner only on macOS and Linux.

## [0.11.0] — 2026-10-31

### Added

- Export Results as HTML (File menu, or "Save results as HTML..." in the output settings of the results panel) saves the results of a script as
  one page that opens in any browser, with the colours of the theme they were drawn in.
- `Util.Highlight`, `Util.HighlightIf`, `Util.WithStyle` and `Util.WithHeading` (LINQPad-compatible) dress a value in the output of
  `.Dump()`: a highlight, CSS declarations, or a heading above it. They work on their own and inside what is dumped, such as a
  column of a table.
- SQLite connections: foreign keys become navigation properties (`order.Customer`, `customer.Orders`), and the connection form has a **Browse...**
  button for the database file.
- A new connection type, **OpenAPI/Swagger**, has the settings of an HTTP connection (base address, headers, timeout) and finds the API's OpenAPI or Swagger
  document (JSON) at the usual addresses under the base address. The script gets a typed method for each operation and a class for each schema
  (`await Connections.Pets.GetPetAsync(7)`), and Tools → Connections lists the operations by tag, with their parameters, bodies, answers and models.
- gRPC connections: the address is entered as host and port with a **Use SSL** checkbox, as gRPC addresses usually are; the script file keeps the same
  single text as before (`https://host:port`), and a bare `host:port` in a file is read as secure.
- Tools → Connections: connections show the icon of their type and the outcome of the last test as an icon (passed, failed, running) instead of text, and
  the reload button of the browser is an icon.
- Tools → Connections: the resource browser of a gRPC connection lists the methods of each service with their request and response messages and
  whether they stream. Test Connection no longer prints the list of services: it loads the contract into the browser.
- Tools → Connections: the resource browser of a database shows the tables, their columns with types, `null`/`not null`, primary keys and foreign keys
  right in the tree, reads the database as soon as the connection is selected, and a path relative to a script's folder can be browsed by choosing
  that folder.
- A SQLite connection adds the Entity Framework Core release that fits the script's target framework (8.0 for net8.0, 9.0 for net9.0), not always 10.
- Run → Clear Results (Ctrl+Shift+L, Cmd+Shift+L on macOS) empties the results panel of the tab.
- `Util.WithCssClass` (LINQPad-compatible) dumps a value inside an element with a CSS class of your own, and `Util.HtmlHead.AddStyles` adds the
  rules for it to the output.
- Format Selection (Edit → Format Selection, Ctrl+Shift+F, or Cmd+Shift+F on macOS) reformats the lines of the selection, or the
  line of the caret, and leaves the rest of the script alone. Invoklet also formats as you type: after a `;` the statement, after a
  `}` the block with its header. Preferences → Editor → "Format the statement after ; and the block after } as you type" turns it off.
- Quick Open (File → Quick Open…, Ctrl+,) opens a script by name. Type part of the name or the first letters of its words;
  the list shows each script with its folder and when it was last changed, the recent ones first. It searches your scripts and
  the bundled samples (each can be switched off), and with "Search inside" it also finds scripts by their text; "Include
  other file types" adds the other files of the scripts folder, which open in the text editor.
- Logging can be turned down or off in Preferences → Logging: Off, Fatal errors only (crashes of Invoklet itself), Errors,
  Warnings, Information (as before) or Debug. The change takes effect at once, and with logging off no log file is made.

### Fixed

- The system keychain (macOS Keychain, Linux Secret Service) is no longer asked to unlock the Secret Store's key when Invoklet starts or when a
  script runs that does not ask for a secret. Only a script that mentions `Util.GetSecret` or `Util.SetSecret`, or whose connections use a
  secret, reads the key, and listing the names of the secrets (in the connections panel and windows) does not need it.

## [0.10.5] — 2026-10-30

### Fixed

- The icon of the window and the taskbar on Windows is larger where it was hardest to read: the small sizes of the icon
  show the hammer and the grid closer, and the icon in the title bar of the window is 20 pixels instead of 16.
- The labels of the buttons of dialogs and forms sit in the middle of the button, both ways, instead of at its top left
  corner, which made a button look taller than the text in it, the blue one above all.
- The edge of a secondary button, and of the text boxes, drop-downs and number fields beside it, is now clearly visible in
  every theme, so a secondary button looks as tall as the filled blue button next to it instead of smaller, as in Invoklet
  Midnight.
- The accent colour of the primary buttons is calmer in Invoklet Midnight, Rider Dark and VS Code Dark: less saturated, with
  the white label still at least 4.5 times as light as the button.

## [0.10.4] — 2026-10-30

### Fixed

- The application icon on Windows fills its frame again instead of sitting in a margin, so it is no longer
  small in the taskbar, the title bar and the Start menu.
- File-tree delete, rename and move operations now handle folders and open tabs consistently, including
  unsaved tabs and Save As during the operation.
- Closing the window or saving the session now waits for pending workspace operations and tab saves to finish,
  so the snapshot cannot capture a half-completed change.

## [0.10.3] — 2026-10-30

### Changed

- Go to Definition and Find References now use the same navigation behavior for source symbols,
  generated connection code, implementations and library members.
- Completion and hover processing cancel obsolete requests when the text or active tab changes,
  keeping suggestions and diagnostics aligned with the current editor content.

### Fixed

- Hover diagnostics now use the positions captured with the hovered text, so editing the document
  while a tooltip is being prepared cannot attach an old diagnostic to a new location.
- Closing a tab or replacing a navigation request no longer leaves the previous request running.

## [0.10.2] — 2026-10-30

### Changed

- Refine the application icon with a raised hammer, three sparks and shaded surfaces across
  windows, desktop packages and documentation.
- Keep the text and output of only the three most recently used tabs in memory. The other tabs
  keep their window, but their text, output and syntax colouring wait on disk and come back, with
  unsaved changes, caret and scroll position, when you select the tab or save it. A tab that is
  running, or whose run ended while you were on another tab, keeps its content. A closed Markdown
  preview is released instead of kept hidden.
- Keep the output of a script's last run in the script's build folder, next to its library, and
  show it again when the script is opened. A script that is not saved yet has no such folder, so its
  output is kept only while Invoklet runs.

### Fixed

- Closing a tab or an editor window no longer leaves a background highlighting thread behind.

## [0.10.1] — 2026-10-29

### Changed

- RunPad is now Invoklet, hosted by Tervforge, with a new application icon and updated documentation.
- The script-format library is now `Invoklet.Format.MdRun`, with `MdRun` model and parser names.
  Scripts now use the `.inv` extension; the Markdown/YAML document syntax remains unchanged.
- **Breaking change:** rename existing `.rpad` scripts to `.inv` to use them in the script tree and
  File → Open. New files, bundled examples and LINQPad conversions use `.inv`.
- **Breaking change:** assemblies, namespaces, command-line executable and application data paths
  now use the Invoklet name. Existing settings, recovery sessions and secrets are not automatically
  migrated from the former RunPad folders. Scripts that explicitly reference `RunPad.Runtime` must
  use `Invoklet.Runtime` instead.
- **Breaking change:** environment variables use the `INVOKLET_` prefix: `RUNPAD_SECRETS_FILE` is
  now `INVOKLET_SECRETS_FILE` and `RUNPAD_WAYLAND` is `INVOKLET_WAYLAND`.
- On macOS and Linux the Secret Store's values are encrypted with a key kept in the macOS Keychain or
  the Linux Secret Service, as they already were with DPAPI on Windows; a plain-text store is
  encrypted when Invoklet starts. Without a Secret Service on Linux they stay plain text, and the
  Secret Store window says so. A script reads an encrypted store only when Invoklet or the
  command-line runner starts it.
- `Util.GetSecret` asks for a secret the Secret Store doesn't have yet, masked, in the input bar,
  as LINQPad's `Util.GetPassword` does, and Invoklet keeps the answer in the store. Under the
  debugger and in the command-line runner a missing secret still raises `KeyNotFoundException`.
- **Breaking change:** `Util.GetPassword(prompt)` is removed. It only asked for masked text and kept
  nothing, while LINQPad's `Util.GetPassword(name)` reads a saved password: use
  `Util.GetSecret(name)`, which asks, masked, for a secret it doesn't have and keeps it.
- `Util.SetSecret(name, value)` saves a secret from a script, as LINQPad's `Util.SetPassword` does.
  Importing a `.linq` file turns LINQPad's `Util.GetPassword(name)` and `Util.SetPassword(name, value)`
  into `Util.GetSecret` and `Util.SetSecret`.

### Fixed

- Use the updated application icon in windows, executables and desktop packages.
- Restore platform-specific window decorations and desktop integration on macOS, Windows and Linux
  after the application rename.

## [0.10.0] — 2026-10-28

### Added

- Scripts expose declared arguments as typed `Arguments` properties with C# completion. Selected
  sets and command-line overrides supply the same values during execution and debugging.
  Argument metadata uses typed declarations, defaults and presets; the raw YAML `args:` field and
  the extra-arguments editor have been removed. The script's `args` array remains available.
- C# completion offers `name:` where an argument starts, for the parameters of the call that are
  still open: those of the overloads the arguments typed so far fit, not given by position or
  by name yet. It works for methods and constructors.
- C# completion offers types from every reference of the script that aren't imported yet, not just
  from packages: framework types such as `StringBuilder` once three letters are typed, and the
  script's own assemblies. Accepting one adds its `using`. Types that share a name, such as
  `JsonSerializer` in two libraries, are each offered with their namespace instead of not at all.
- The completion list matches the starts of the words in a name: `ArgEnv` or `ae` finds
  `ArgumentsEnvironment`, `SBu` finds `StringBuilder` and `HC` finds `HTTPClient`.
- Enum arguments generate real enum types: an `env` declaration exposes `Arguments.Env` as
  `ArgumentsEnv`, with values such as `ArgumentsEnv.Dev` and `ArgumentsEnv.Prod` in C# and Visual Basic.
- **Toggle Line Comment** (Ctrl+/, Cmd+/ on macOS) comments or uncomments every line the selection
  touches, or the caret's line, with `//` in C# and `'` in Visual Basic. It is one undo step, and its
  key can be changed in Preferences → Keyboard.
- The sidebar's **Connections** section shows the saved connections as a tree, in groups you make:
  new, renamed, nested (up to three levels), reordered and deleted groups, with connections moved by
  drag and drop or **Move To** in the context menu; connections outside any group stay at the top.
  Deleting a group keeps what was in it, moving it up a level. Groups are stored beside the
  connection list and never change a script; a link badge marks the connections the active script
  uses. Enter or a double click opens a connection in Tools → Connections.
- A connection from that tree is added to the active script with **Add to Script** in its context
  menu or by dragging it onto the editor. When its driver needs NuGet packages the script doesn't
  have, RunPad asks first and adds them with it.
- Connections that can't be used as they are — no driver for them, settings the driver rejects, a
  secret or environment variable that isn't there, or a contract that couldn't be read — are marked
  in the tree with a warning that says why, and so is a group that contains one. A connection whose
  contract is being read shows it, and one still using a contract read earlier after a failed refresh
  is marked as out of date. **Refresh** in a connection's context menu reads its contract again
  (gRPC) or checks it again; **Refresh All** does it for every connection.
- On Linux in a Wayland session, RunPad runs natively on Wayland and draws its own window frames:
  rounded corners, a shadow, a border in the theme's colors and, in every window, a title bar that
  matches the main window. The mouse pointer follows the desktop's cursor theme. If a window
  misbehaves, **Native Wayland window** in Preferences → Interface → System turns this off after a
  restart (or start RunPad with `RUNPAD_WAYLAND=0`) to use XWayland and the system frame.
- On KDE, **Remember window position and center dialogs** in Preferences → Interface → System adds
  two window rules to KDE's settings: KDE puts the main window back where it was and opens dialogs
  in the middle of the screen. Turning it off removes them.
- The main window's size, and whether it was maximized, are kept between runs.

### Changed

- On macOS, the native titlebar is kept separate from the compact application toolbar, with a
  larger aligned sidebar toggle.

- The main window on macOS draws its header into the title bar while retaining the native
  traffic-light controls, resizing and the system menu bar.
- Sidebar tree hover now affects only the row under the pointer. Script selection is more subdued,
  while Connections and Samples use transient hover and keyboard focus instead of a persistent
  selected-row fill. Expanded branches have subtle dotted indentation guides, and section headers
  use distinct plus/minus accordion markers.
- The sidebar's Queries and Examples tabs became three full-width sections that open and close on
  their own: Connections, Scripts and Samples. Open sections share the sidebar's height and each
  scrolls on its own; which sections, connection groups and sample folders are open is kept between
  runs. Samples are a tree of folders. Trees in the sidebar start closer to the edge.
- Typing `{` in C# no longer inserts `}`. Instead, pressing Enter in a new, still empty class,
  struct, record or interface body offers a property template: Tab inserts it, any other key leaves
  the code as it is.
- The `prop` and `propg` snippets have fields: after inserting one, Tab moves from the type to the
  name, and Enter or Escape leaves the snippet.
- **Wrap long lines in results** moved from Preferences to the gear menu beside the output tabs,
  now called **Output settings**, next to the exception break options.
- In Tools → Connections, the test status under a connection shows the whole test result as a
  tooltip, so a status cut short in a narrow list can still be read.
- On Linux, the interface uses the desktop's own font (as VS Code does) instead of the bundled
  Inter.
- **Restore open tabs and unsaved changes** moved from Preferences → Interface to Preferences →
  Editor.
- Every window has the same title bar as the main window — its colors, title and window buttons —
  on Windows, macOS (with the main window's own traffic-light buttons) and Linux on Wayland,
  instead of the system's. A dialog that can't be resized has only a close button on Windows and
  Linux; on macOS its minimize and zoom buttons are dimmed.
- In C# completion after a value's dot, RunPad's own `Dump` is chosen first when it matches what
  you typed as well as another member does: `.D` selects `Dump`. The list stays alphabetical.

### Fixed

- C# parameter info no longer runs off the editor with a long signature: it takes at most 80% of the
  editor's width, a signature that doesn't fit puts each parameter on a line of its own, and long
  documentation wraps. Signatures in parameter info, completion and tooltips show type arguments,
  such as `Dictionary<string, List<int>>` instead of `Dictionary`.
- In C#, parameter info follows nested calls: inside `Send(new Message(` it shows `Message`, and
  once its `)` is typed it shows `Send` again, at the right parameter. A named argument such as
  `timeout:` selects the overload that has it and marks that parameter, wherever it is in the list.
- At startup the splash screen stays up, saying "Opening scripts…", until every reopened tab has
  its header and the active one shows its script, so tabs no longer appear one after another in the
  window.
- The menu bar's dropdowns and submenus take the theme's colours and look like the context menus,
  with the same text size and spacing, and a submenu opens beside its menu instead of over its edge.
  Menu items are highlighted with rounded corners everywhere, inset from the menu's rounded border.
- Dropdown lists take the theme's colours too and look like the menus: the same background,
  border, corners and spacing, with rounded rows.
- Buttons take the theme's colours instead of Fluent's grey, and a form's buttons are as tall as
  the fields beside them, so a row of them lines up.
- In the Arguments tab every row's value starts in the Value column, also for an enum, and an
  enum's default is picked from its values.
- The Dependencies window's add, update and remove actions in lists, its paging arrows and the
  argument and set buttons are icon buttons with tooltips, as tall as the fields beside them.
- A script with an optional text or list argument no longer gets two CS8669 warnings about
  nullable annotations in its results.
- Windows, dialogs, menus, dropdowns, tooltips and the editor's completion list, parameter info
  and value tips all have the same rounded corners, set by the theme; the splash screen and the
  editor toolbar no longer use a radius of their own.
- While debugging, hovering a variable shows its value again in more places: over `c` in
  `c.Dump()` the tip shows `c`, not the whole call. The value tip opens as soon as the pointer
  rests on the variable and stays open while the pointer moves into it. Its members are a tree
  like the one in Rider: each opens under its own parent, at any depth, folds back, and scrolls
  when long, with the name, type and value of every member on one row.
- Stopping a debug session clears its paused/running state, current-line highlight and timer when
  execution ends, so the toolbar no longer remains stuck in debugging mode.
- New untitled tabs get their next available numbered name, and untouched blank tabs are not
  treated as unsaved work during recovery or application close.
- On macOS, Control-click works as a right click: it opens context menus and selects the row under
  the pointer, in the sidebar, the editor and every other window.
- With result wrapping on, ordinary output and errors wrap at the pane width too, long unbroken text
  included, so no horizontal scroll bar into empty space is left; spaces in output are kept.
- The classes RunPad generates for a gRPC connection use a nullable-annotations-only context
  (`#nullable enable annotations`), so they keep their nullable annotations without reporting
  nullable warnings of their own — CS8669 and the warnings generated code shouldn't raise.
  Descriptions cached by an earlier RunPad are read again, so scripts that already have one get the
  new directive too. RunPad's own connection wrapper is unchanged.

## [0.9.5] — 2026-10-24

### Changed

- C# completion now suggests values that fit method and constructor arguments and object initializer
  properties, including compatible variables, enum members and common literals.
- Adding a connection that needs NuGet packages now asks for confirmation in a separate dialog.
- In `--compile-only` mode, warnings and errors go to stderr, leaving stdout free of diagnostics.

### Fixed

- The Help menu and its separator follow the active theme.
- UTF-32 big-endian files with a BOM retain their encoding when opened and saved.
- A failed run keeps the IL from the last successful build available until another build succeeds.
- gRPC connection testing works with reflection servers that ignore an empty service-list request,
  including the Postman Echo server, and explains common HTTP/2 and TLS mismatches.
- Generated gRPC clients no longer show nullable-context warnings from their generated code.
- Closing Dependencies while a connection confirmation is pending cannot add the connection later.

## [0.9.4] — 2026-10-23

### Added

- Assembly Explorer now keeps large assembly trees responsive while loading and highlights IL in
  the code pane and the script editor's IL tab.
- Dependencies now shows package dependencies, license information, and the project or homepage
  link when NuGet supplies them.
- Dependencies can create and add connections directly, with a confirmation that lists any new
  NuGet packages and versions before changing the script.
- Script launch progress now identifies restore, connection contract generation, compilation, and
  execution stages, and reports which stage failed.
- Dependencies → Connections has **Refresh** for a gRPC connection: it reads the server's services
  again after they change, and open scripts that use the connection get the new classes at once.
  The command-line runner does the same with `--refresh-connections`.

### Changed

- gRPC connection schemas and IntelliSense context updates no longer block the editor while they
  are being prepared; stale completion and analysis results are discarded when newer code or
  connection context is available.

### Fixed

- Saving the Secret Store while another RunPad window saves it, or while a running script reads it,
  now waits a moment and tries again; if the store stays in use, the window says so instead of asking
  to check access and disk space.
- A Secret Store file that is a symbolic link stays one when saved: the file it points to is updated.
- A temporary file left by a Secret Store save that was interrupted is removed by the next save.
- In Tools → Connections, editing a connection while Test Connection is still waiting no longer
  shows the answer for the old values afterwards, nor reads a gRPC server's services for values that
  were never tested.
- Saving a script keeps front matter settings RunPad doesn't know intact in more cases: a block of
  text marked to keep its final empty lines (`|+`) keeps them, and a YAML alias (`*name`) of another
  setting is saved as the value it stood for instead of a dangling reference. A script whose
  settings use such an alias, including in its connections, now opens instead of being reported as
  invalid.
- The startup notice about drafts kept unchanged no longer says their data couldn't be read when it
  could, and only the session that had taken them over can't be checked now; it says so instead.

## [0.9.3] — 2026-10-23

### Changed

- Long lines in results now wrap at the window width, including long unbroken text, with a new
  "Wrap long lines in results" setting under Editor preferences; the existing editor setting is
  renamed "Wrap long lines in code editor" and only affects the code.
- `.Dump()` no longer cuts a string off after 500 characters: the whole value is shown.
- Adding a connection in Dependencies that needs new NuGet packages now asks for confirmation,
  listing the packages and versions, before writing them to the script.

### Fixed

- Closing the Connections or Secret Store window with Cancel, Escape or the close button now asks
  whether to save unsaved edits instead of silently discarding them.
- The cached description RunPad reads for a gRPC connection (its services) no longer accumulates
  forever on disk for connections removed, renamed or changed: unused files older than 30 days are
  reclaimed at startup.
- A Program script whose first lines are `using` directives — including the one RunPad writes when
  switching a script from Statements to Program — now compiles instead of failing to build.
- A Program script whose entry point is a `static Main` no longer shows a spurious "entry point of
  the program is global code" warning in build results or the output panel. RunPad's generated
  type name `__RunPadProgram` is now reserved in C# scripts; the synthetic method name
  `__RunPadRun` is reserved in Program scripts. Declaring either produces a clear diagnostic.
- Build errors and warnings now point at the matching line of your code. They used to be off by
  the lines RunPad adds around it (front-matter namespaces, the generated Program wrapper); a
  message about RunPad's generated text now has no line number instead of a wrong one.

## [0.9.2] — 2026-10-21

### Added

- A startup screen appears while RunPad checks for the .NET SDK and debugger before opening
  the workspace.
- C# and Visual Basic scripts define the `RUNPAD` preprocessor symbol, so source can conditionally
  include RunPad-specific code.

### Changed

- Breakpoint conditions are edited in a dialog centered on the window; Escape cancels the edit.
- Go to Line uses a compact dialog with rounded corners and a themed border.

### Fixed

- Startup failures keep a working Close button, and quitting during SDK checks does not resume startup.
- Borderless dialogs use an opaque themed background when window transparency is unavailable.

## [0.9.1] — 2026-10-21

Bug fixes for breakpoints, indentation and large gRPC contracts.

### Fixed

- Breakpoint conditions now open in a small popover next to the breakpoint, with C# validation
  and suggestions for names and members in scope. An invalid condition cannot be applied; Escape
  or clicking outside cancels the edit.
- Changes to a breakpoint's condition or enabled state now reach a running debug session.
- Control-click in the breakpoint margin on macOS opens the condition editor instead of toggling
  the breakpoint.
- Editor preferences now control tabs versus spaces and indentation width consistently for typing,
  automatic indentation and C# formatting, and one editor's settings no longer change another's.
- Cached runs restore missing or changed runtime dependency files before starting the script.
- Scripts with large gRPC connections stay responsive: the generated messages and clients compile
  once into a cached assembly that is reused when only the script changes, and IntelliSense uses
  it after the first build. Changing the target or dependencies rebuilds it.
- Connection schemas that have not changed are no longer re-read on every editor refresh, and a
  replaced schema file is picked up.
- The script's IL viewer stays responsive on large disassemblies: it shows only the visible lines
  and builds its text in the background.

## [0.9.0] — 2026-10-20

Connections and secrets: keep your HTTP APIs, gRPC servers and SQLite databases in one place,
give a script a typed client for each, and keep passwords and tokens out of scripts.

### Added

- Tools → Secret Store keeps passwords, tokens and keys out of scripts: save them by name and read
  them with `Util.GetSecret("name")`. The store belongs to you on this computer, encrypted for
  your account on Windows and readable only by you on macOS and Linux; values stay hidden until
  you choose Show. A missing secret fails with a message naming it and the store, and a store
  changed in another window is never overwritten.

- Connections: Tools → Connections keeps your own HTTP APIs, gRPC servers and SQLite databases in
  one window, with a form for each kind and a Test Connection button. Passwords and tokens are
  written as `${secret:name}` (from the Secret Store) and other values as `${env:NAME}`, so the
  connection itself holds no secret.

- Dependencies → Connections adds your connections to a C# script, which keeps its own copy under
  `connections:` in its front matter and gets a client for each in its code, with completion as
  soon as the change is saved; Import to Your Connections keeps a script's connection, for
  example one from a shared script. The libraries a connection needs are added to the script's
  packages, like any other package. The command-line runner builds connections too.
  - An HTTP connection is an `HttpClient` with its base address, headers and timeout set:
    `Connections.Billing.GetStringAsync("invoices")`.
  - A gRPC connection has a client for each of the server's services, such as
    `Connections.Inventory.Stock.GetItemAsync(…)`, with the messages' classes. RunPad reads the
    services through gRPC server reflection and writes the classes with `protoc` from the
    Grpc.Tools package; Test Connection reads them again after the server changes.
  - A SQLite connection names a database file, relative to the script's folder or a full path,
    and is an Entity Framework Core context with a set for each table and view, such as
    `Connections.Shop.Customers.Where(c => c.City == "Oslo")`, saved with `SaveChanges()`. Views
    and tables without a usable primary key are read only, and the whole file can be opened read
    only.

  Secrets stay out of scripts and their files: a script reads them when it runs, and RunPad reads
  them only to test a connection or to read a gRPC server's services. A connection that can't be
  read fails the build with the reason, which the Connections tab shows too.

- C# scripts can allow unsafe code (pointers, `sizeof` of your own structs) with "Allow unsafe
  code" on the Dependencies window's Compilation tab, saved as `allowUnsafe: true`. It is off
  unless a script turns it on, also for imported LINQPad queries. It is a compiler setting, not a
  sandbox.

- Execute Selection also runs selected statements in Program scripts, such as lines inside
  `Main`, on their own. A selection that uses a method or variable declared outside it explains
  the compile error instead of running the whole program.

### Changed

- With draft recovery on, closing RunPad with unsaved tabs asks once: Save All (the usual Save and
  Save As, including the question about files changed on disk), Keep in Stash (close without
  writing the files; the changes reopen next time) or Cancel. A cancelled or failed save, or a
  stash that could not be written, keeps RunPad open.

- Starting RunPad restores unsaved drafts without a message box, including drafts of another
  RunPad window that was closed meanwhile. A draft of a file that is already open comes back as an
  untitled copy naming the file, so neither version is overwritten: it keeps finding the file's
  relative references and can't be saved over that file. Draft data that cannot be read is kept
  unchanged and named in a dismissible notice; sessions with only saved files no longer cause a
  warning on every start.

- Saving a script keeps front matter keys this version of RunPad doesn't know, such as settings
  from a newer RunPad, instead of dropping them.

- A Program script written as a classic C# program (a class with a `static Main`, with using
  directives and namespaces) runs as written, as in LINQPad; scripts with a LINQPad-style `Main`
  are unchanged. A missing or ambiguous entry point is reported by the compiler.

- Settings windows have Save and Cancel buttons that follow the selected theme, and the exit
  dialog lists unsaved tabs on separate lines.

### Fixed

- Packages with native libraries (such as SQLite's) work in scripts on Linux with a .NET built by
  the distribution (for example Ubuntu's `dotnet` packages), which reports its own runtime
  identifier: the libraries for the portable one (`linux-x64`) are now placed next to the script.

- C# Program scripts can declare extension methods and custom awaiters alongside Main, as in
  LINQPad: static classes are compiled outside the generated class, other types stay nested in it,
  so a type an extension uses (such as its receiver) must be internal or public. The editor keeps
  navigation, diagnostics and code actions aligned with the original script.

- Program scripts choose and invoke their entry point using the selected framework's conditional
  compilation symbols, including `DEBUG` and `TRACE`.

- A C# Statements script with nothing to run (only comments, using directives or preprocessor
  lines, like many LINQPad readme queries) runs and finishes without output instead of failing
  with CS5001. Syntax errors and scripts with only declarations still fail as before.

- Per-script C# imports work with global using directives in the source, in both compilation
  and editor diagnostics.

- Importing C# LINQPad queries keeps LINQPad's standard namespace imports alongside the query's
  own, so names such as StringBuilder and XDocument resolve without editing code.

## [0.8.0] — 2026-10-19

### Added

- Run > Execute Selection runs selected Statements without saving the script. Stop and Run Again
  waits for the previous run to finish cancelling before starting a fresh run. Both commands have
  configurable shortcuts.

- Draft recovery can keep open tabs and their unsaved text locally on normal exit, including
  script arguments and references, without writing those changes to the original files.

- File > Open (Ctrl+O, or Cmd+O on macOS) opens .rpad scripts from any folder. Recent Files keeps
  the last 50 paths across restarts and can be cleared without deleting files. Opening an already
  open script activates its tab and preserves unsaved edits.
- A Markdown preview of the script, as in VS Code: View → Markdown Preview (Ctrl+Shift+V) shows the
  whole document in place of the editor, and View → Markdown Preview to the Side (Ctrl+Alt+V) beside
  it; a button on the tab's toolbar shows or hides it. The header is shown as a table of settings,
  the text around the code as formatted Markdown and the code highlighted in the editor's colors;
  the preview follows the text as you type. Side by side, the editor and the preview scroll together.
- An open script follows its file when another program changes it. A tab without unsaved changes
  reloads by itself when you come back to RunPad; one with unsaved changes asks whether to reload or
  keep your version, and doesn't ask again about the same change. A reload can be undone with Undo.
  File → Revert to Saved goes back to the script as saved on disk, asking first if that drops
  unsaved changes.

### Fixed

- Match feedback remains visible in compact search. Recovery warnings ignore other sessions with
  empty workspaces while retaining warnings about unreadable draft data.

- Execute Selection excludes unselected fragments of rectangular selections. Narrow search panels
  keep navigation and replacement actions accessible; flyout text follows the interface palette.
- Recovery skips damaged sessions when an older readable session exists, reports other retained
  sessions, and blocks native-menu actions during startup restoration.

- Session recovery waits for pending Save As and file moves before closing, preserves untitled
  tab titles, and falls back to the previous checkpoint when the latest snapshot is damaged.

- Search and replacement shortcuts can be changed or disabled in Preferences, and their button
  hints follow the assigned keys. Assembly Explorer navigation hints follow your keys too.

- Selected result text can be copied with the system keyboard shortcut, including Cmd+C on
  macOS; Select All also follows the platform shortcut.

- Markdown preview mode and editor, output and debugger split positions are shared across tabs,
  including newly opened tabs; toggling preview keeps the chosen split.

- Opening or reloading scripts preserves literal `${0}` text. Reload and Revert to Saved leave
  tabs alone if a run or save starts, or their saved version changes, while a dialog is open.

- Opening a script no longer fails while Recent Files refreshes the native macOS menu.
- Input sent to a script handles failures after Stop or process exit without leaving an unobserved
  task error. Hidden input fields are cleared, and late submissions cannot change a newer prompt.

## [0.7.0] — 2026-10-18

### Added

- A script's command-line arguments can be set with `args:` in its header. The script reads them
  from `args` — in C# scripts, in `Main(string[] args)` and in Visual Basic scripts of statements —
  when it runs in RunPad, under the debugger and from the `runpad` command-line runner.
- `runpad` understands the command lines of LINQPad's `lprun` and NetPad's `npad`: `runpad script.rpad
  Hello World` passes `Hello` and `World` to the script, `run` may come first, and
  `-lang=e`/`--kind expression`, `-s`/`--sdk 9` and `-compileonly` override the script's kind and SDK
  or only compile it. These options are read even after the script, up to `--`; everything after
  `--` goes to the script as it is. A missing or unrecognized `--sdk` or `--kind` value stops the run
  with an error, and options it can't handle yet, such as `-format` or `-e`, are reported instead of
  being passed to the script.

### Changed

- Search uses a compact editor-wide strip with replacement on a second row. Search fields,
  quick-fix menus, tooltips and flyouts now follow the selected interface palette.

- `runpad` exits with code 2 instead of 1 when the script did not run — a bad command line or
  file, no .NET SDK, or a compile error — the same code as NetPad's `npad`.

### Fixed

- Closing a running script no longer faults while cancellation finishes; unexpected run and stop
  errors are logged and reported without escaping the editor action.

- In the installed RunPad app, the editor no longer marks `.Dump()` as an error once it has loaded the
  script's .NET target, while the script itself runs fine.
- Switching the theme recolours keywords, strings and semantic colours in every open script and code
  window: at once in the one shown, and in other tabs when they are next shown. A tab opened only
  after the switch no longer appears in the previous theme's colours.
- The unsaved-changes dialog separates the file name from its explanation and gives Save, Cancel
  and Don’t Save clearer, consistent actions in light and dark themes.

- Fixed a startup crash in self-contained macOS builds when framework assemblies appeared more
  than once while opening a script or selecting its .NET target.

- Saving a script preserves reference paths containing YAML punctuation, whitespace and Unicode
  characters instead of corrupting the file or changing the path.

- Editor diagnostics and refactorings use the selected .NET target's C# version and conditional
  compilation symbols, matching compilation when switching targets, and update as soon as another
  SDK is selected instead of after the next edit.
- The editor no longer reports errors for code completed by the .NET source generators, such as
  `[GeneratedRegex]` methods and System.Text.Json serializer contexts, and completes their members.
  The errors and warnings those generators report themselves, such as an invalid regex pattern, are
  now shown in the editor and listed with their line in the build output.
- In Program-kind scripts, lightbulb actions such as Add braces, Add accessibility modifiers or Wrap
  expression no longer indent the code they change one level too deep.
- A cancelled analysis no longer leaves cached lightbulb actions from an earlier edit.
- Saving no longer silently replaces a script that another program changed after RunPad opened or
  last saved it. RunPad asks whether to save under another name, overwrite the file or cancel, also
  when changing the script's settings, running or debugging it, closing, quitting, or renaming,
  moving or deleting it; a script that wasn't saved that way doesn't run.
- A script's relative `references:` are found next to the script itself, the same way when running
  in RunPad, with the `runpad` command and in the editor, which now also knows their types. Paths
  are saved with `/` on every system, Windows paths are still read, and a reference that can't be
  used here (a Windows path on macOS or Linux, `C:lib/...`, or a relative path in an unsaved script)
  is reported instead of silently ignored. Save As into another folder keeps relative references
  pointing at the same files.

## [0.6.0] — 2026-10-17

### Added

- **Preferences → Interface → Interface scale** makes everything in RunPad's windows larger or
  smaller — text, icons, spacing and click targets of the panels, tabs, results, debugger, dialogs,
  menus, tooltips and code completion, and the code itself. Choose 90% to 200%; **Reset to 100%**
  brings back the usual size. The menu bar at the top of the screen on macOS stays as the system
  draws it.

### Changed

- The debugger keeps Threads and Call Stack in permanent tables with compact text headings and
  a draggable divider, beside Locals and Watch.
  An always-visible settings button opens exception break options. Panel views use soft
  theme-defined selectors. Watch actions use compact plus/minus buttons with tooltips; the settings
  icon has a trailing inset.
- The status bar uses a neutral theme background and readable text, with a small coloured state
  indicator. Light themes use darker status colours. Scripts that have not run yet show Ready
  with neutral grey text and indicator.

- Keyboard focus now uses one rounded theme-defined ring across buttons, tabs, dropdowns, trees
  and text fields. Each theme controls its colours, thickness and corner radius independently
  of selection colours; primary buttons no longer add a second focus border.

- Editor preferences are grouped into font and zoom, display, editing, and new-file defaults,
  with aligned fields and the same settings and keyboard behavior.

- Code zoom (**View → Zoom In/Out**, Ctrl+wheel or Cmd+wheel on macOS, and the percentage in the
  status bar) is now one setting for all editors: every open tab and every tab opened later shows
  code at the same zoom, and it is kept when RunPad restarts. It works on top of the interface
  scale — 100% is the interface-scaled font size — and the wheel moves through the same steps as
  the menu. **Preferences → Editor → Code zoom** shows it and resets it on its own. Files opened in
  their own editor window now use the editor font, size and zoom too.
- In dialogs, the button that **Enter** presses (OK, Save, Rename…) is now shown in the theme's
  accent colour, with a visible ring when it has keyboard focus, so the main action stands out;
  **Enter** and **Escape** work as before. The dividers between the side panel, the editor and the
  Results panel are now thin lines; they are dragged in the same place as before.

### Fixed

- Closing a running script no longer faults while cancellation finishes; unexpected run and stop
  errors are logged and reported without escaping the editor action.

- IntelliSense checks framework APIs against the script's selected .NET target when its reference
  pack is available, including when a script without packages is first opened, before any run.

- IntelliSense no longer reports duplicate-type errors when a NuGet package includes an assembly
  also provided by the framework; package updates use the same overlap selection as compilation.

- Editor diagnostics, quick fixes and refactoring titles stay in English, matching the interface,
  instead of following the operating system language.

- Panel dividers now meet their adjacent panels without empty bands on either side of the line,
  including in Preferences. The invisible drag target still extends over both panel edges.
- Debugger tabs wrap when the panel is narrow, keeping every tab visible and clickable.

- **Queries** no longer lists folders whose names start with a dot, such as `.obsidian` or `.git`,
  or anything inside them, so a queries folder that is also an Obsidian vault or a Git repository
  shows only your scripts. Folders and files on disk are not touched.
- **Queries** now updates when a folder is created, renamed, moved in or deleted outside RunPad —
  in Finder, a terminal or Obsidian — also for folder names with a dot, such as `project.v2`. Before,
  only changes to `.rpad` files were noticed. Changes inside dot folders such as `.obsidian` and
  to other kinds of files no longer cause a refresh.
- Easier to read: the hit-count hint of the breakpoint condition dialog wraps instead of being
  cut off, a long version in **About RunPad** ends with "…" and shows in full as a tooltip, error
  messages name what failed and show the details in normal text instead of all red, and grey
  secondary text is a little darker in the VS Code, Rider, Visual Studio and RunPad Warm light
  themes so that it stays readable. Selected items in Rider Light, RunPad Midnight and RunPad Warm
  Light are easier to read as well.

## [0.5.0] — 2026-10-15

### Added

- A Program script's `Main` can take the command-line arguments and a cancellation token —
  `Main(string[] args)`, `Main(CancellationToken ct)` or `Main(string[] args, CancellationToken ct)` —
  and can return `int` or `Task<int>` as the exit code. With several `Main` overloads, the one that
  takes the most is called.
- `Util.CancellationToken`, cancelled when you press **Stop**. A script that uses it — or a `Main`
  that takes a token — gets up to 3 seconds to close files, connections and child processes before
  RunPad ends it; other scripts still stop at once.
- A new Program script starts with a `Main` method, with the caret inside it. Switching a script
  to **Program** wraps its code in `Main` — `async Task Main()` when the code awaits — and keeps
  methods and types after it; one **Undo** brings the old code back. Visual Basic scripts get a
  `Module` with `Sub Main()`.
- An **Examples** tab next to **Queries** in the panel on the left, with sample scripts that come
  with RunPad. Clicking one opens it as a new, unsaved script: it does not run, and nothing is
  written until you save it, which asks where to put the copy.

### Changed

- A script runs on the .NET version its `targetSdk` names, in the RunPad window and the
  command-line runner alike. The toolbar's SDK list shows it — **latest (.NET 10.0.100)** keeps
  `targetSdk: latest`, any other entry writes its version — and a version that isn't installed runs on
  the newest SDK with a warning in Results and *(not installed)* in the status bar. Before, `targetSdk`
  was only shown and the newest SDK always ran. New scripts get `targetSdk: latest`.
- The File menu's import command is now called **Import .linq Query...**.
- A new Statements or Expression script created from the file tree starts empty, like one created
  with **File → New File**.
- The editor's gutter is more compact and calmer: a thin line separates it from the code, the current
  line's row is highlighted, and breakpoints and the lightbulb are sized to the text. Fold arrows of
  open blocks appear while the pointer is over the fold column; collapsed blocks always show theirs.
  On a wrapped line, its number, breakpoint, lightbulb and fold arrow sit next to its first row — the
  lightbulb used to appear lower, in the middle of the whole line.
- With the caret at a brace, both braces of the pair are highlighted in the theme's colors, and the
  guide between them is emphasized in the code and in the gutter.
- The panel on the left has **Queries** and **Examples** tabs, styled like the editor's document tabs,
  instead of the *FILES* heading; the file tree is on **Queries**, with everything it did before.
- The lightbulb's column is narrower: just wide enough for the icon, which keeps its size and its
  click area around it.

### Fixed

- When the debugger stops on an exception, RunPad now says so: the status bar shows
  *Paused on FormatException* instead of a plain *Paused*, and the **Debugger** tab shows the
  exception's type, message and stack trace, and whether anything catches it. Stepping from an
  exception nothing catches no longer leaves the debugger waiting with no reply: you are told the
  step isn't possible there and can **Continue** or **Stop**. A debug run that ends with such an
  exception finishes as *Unhandled FormatException*, not *Success*.
- A script's `args` no longer contains RunPad's own internal arguments (`--pid …`); it is empty.
- A .NET SDK installed by the first-run setup is found again after RunPad restarts — on macOS,
  also when RunPad is started from Finder or the Dock. Its path is now saved in
  **Preferences → Languages → .NET**.
- **Cancel** in the first-run setup stops the installer instead of leaving it running in the
  background, so a second install can no longer start next to the first.
- Braces opened and closed on the same line, such as `if (ok) { Run(); }`, no longer get a fold
  marker in the editor's margin; braces spanning several lines fold as before.
- The quick-fix lightbulb is easier to click: an invisible square around it, larger than the icon,
  opens its menu, and it stays the right size when you zoom. Clicks beside the square no longer do,
  and its menu now opens right below the lightbulb — on macOS it could appear in the top-left corner
  of the screen instead.
- Completion, error highlighting and automatic `using`s now see the types of NuGet packages
  added as `latest`, with a floating version (`1.*`) or with a version range: they used to work
  only for an exact version, although such scripts compiled and ran. After a run, the editor uses
  the versions the restore actually chose, including the packages they depend on.
- Code is shown in a real monospace font on macOS: the editor's default font resolved to
  Helvetica there. With **Preferences → Editor → Font family** left at `monospace`, RunPad now uses
  a fixed-width font that comes with the system — Menlo on macOS, Cascadia Mono or Consolas on
  Windows, DejaVu Sans Mono or a similar font on Linux — in the editor, the quick-fix menu, the IL
  view and the breakpoint condition, rename and package dialogs. A font you chose yourself is kept;
  one that isn't installed falls back to that default. Font sizes are unchanged.

## [0.4.2] — 2026-10-14

A new main menu, the same on every system, and shortcuts you can change for every command. On
macOS, RunPad starts again: the 0.4.1 app quit as soon as it was opened.

### Changed

- The main menu has a conventional layout — File, Edit, View, Run, Tools and Help — the same on
  every system. Every toolbar button and shortcut is now in the menu too: undo and clipboard
  commands, formatting, zoom, running and debugging. Dependencies, Assembly Explorer and Preferences
  moved to **Tools**, and **Help** links to the user guide, the release notes and the issue tracker.
- Every keyboard shortcut can be changed in **Preferences → Keyboard**: the page now lists all
  commands — including the editor's (completion, Go to Definition…) and the Assembly Explorer's —
  grouped by area, with **Reset** and a warning when two commands share a key.
- New default shortcuts follow common IDE conventions: **Stop** is **Shift+F5** (was Esc), **Run to Cursor** is
  **Ctrl+F10** and **Ctrl+R** shows or hides the output panel. Shortcuts you changed before are kept.
- On macOS, shortcuts use the Command key where that is the Mac convention (⌘S, ⌘N, ⌘W, ⌘, for
  Preferences…), and ⌘ + mouse wheel zooms the editor.
- On macOS, the menu bar shows each command's shortcut, as the menu does on Windows and Linux, and
  holds only RunPad's own commands: no Hide, Show All, Quit or second About in the application
  menu, and no AutoFill, Start Dictation… or Emoji & Symbols in **Edit**. About is under **Help**,
  and **File → Exit** (⌘Q) quits, as on other systems; ⌘Q also works from Preferences, text editor
  windows and the Assembly Explorer.
- A shortcut changed in Preferences takes effect at once in every open window — the menu, text
  editor windows and the Assembly Explorer — without reopening them.
- RunPad's own analyzers (`RPAD…` warnings) are now an experimental feature, off by default. Turn
  them on in **Preferences → Experimental**.

### Fixed

- The macOS app starts again. In 0.4.1 it quit at once because it could not find its own .NET
  runtime inside the app bundle.
- Quitting asks about unsaved changes in text editor windows together with unsaved tabs, then
  quits; before, answering for a text editor window stopped the quit and RunPad stayed open.
- Updated a component of the in-app NuGet restore that had known denial-of-service
  vulnerabilities (System.Security.Cryptography.Pkcs 8.0.2).
- In the light theme, the children of a selected item in the Preferences tree and in the file
  tree no longer turn white.
- Preferences → Keyboard warns when a file-tree or Assembly Explorer shortcut is also used by a
  command the same keypress reaches, such as the file tree's Delete rebound to New File's key.

## [0.4.1] — 2026-10-14

The first public release.

### Changed

- RunPad is now developed in the open at [tervforge/invoklet](https://github.com/tervforge/invoklet),
  with a [roadmap](ROADMAP.md) and a [contributing guide](CONTRIBUTING.md).
- Every package ships the license texts and `THIRD-PARTY-NOTICES.txt`, which lists every
  third-party component with its license, next to the application.

### Fixed

- Quick fixes that add a `using` directive no longer fail with newer .NET SDKs, which report the
  inserted line as a character-level change.

## [0.4.0] — 2026-10-13

### Added

- A plain text editor window for configuration and other text files.
- The [user guide](https://tervforge.github.io/invoklet-docs/), with screenshots and downloadable
  examples.
- The installers show an end-user license agreement.

### Changed

- The `RunPad.Runtime` library — the one your scripts are compiled against — is now licensed under
  MIT, so programs written in RunPad can be distributed under any license. RunPad itself stays under
  GPL-3.0.
- The status strip and the command-line runner report the script's real exit code: a script that
  calls `Environment.Exit(7)` shows *Exit code 7* instead of *Success*, and a failed compile shows
  *Compilation failed*. Text on standard error alone no longer fails a CLI run.
- Smoother typing in the script editor.
- Avalonia updated to 12.1.4.

### Fixed

- macOS app bundle layout and its ad-hoc signature verification.

## [0.3.0] — 2026-10-12

### Added

- **Editor:** Go to Definition and Go to Implementation (F12), Find References, smart rename,
  symbol occurrence highlighting, inlay hints, object initializer completion, Resolve All Usings
  (Ctrl+Alt+U), zoom in the status strip, and an option to accept completion when typing
  punctuation.
- **Diagnostics:** Roslyn IDE analyzers and refactorings in the lightbulb, grouped by kind with
  icons, and shown only on the caret's line; a master switch for code fixes and refactorings.
- **RunPad analyzers** (`RPAD…`): more than 500 checks for code that always throws at run time —
  constant arguments out of range, invalid literals, wrong argument validation — plus LINQ,
  performance and simplification hints.
- **Assembly Explorer** in the style of ILSpy: several assemblies at once, decompiled C# or IL,
  resources, tabs with back/forward history, search across types and members, Save Code, and Analyze
  (Used By, Uses, Instantiated By, Implemented By, Overridden By and more).
- **Runtime helpers:** interactive input (`Util.ReadLine`, `Util.GetPassword`),
  `Util.ProgressBar`, `Util.Cache`/`CacheAsync`, file helpers (`Util.SaveString`, `LoadString`, …),
  `Util.CurrentQueryPath` and wider compatibility with imported `.linq` scripts.
- **`.linq` import:** a File menu command and `runpad convert` turn `.linq` files into
  `.rpad` scripts.
- **NuGet manager** with package source configuration and authentication.
- **First-run setup** that finds or installs the .NET SDK and the netcoredbg debugger.
- **Installers:** MSI for Windows, `.deb` and AppImage for Linux, unsigned DMG images for Apple
  Silicon and Intel Macs, and portable archives.
- **File tree:** New File, drag and drop to move files and folders.
- The native macOS title bar and system menus; the same application menus on every desktop
  platform; the app icon on every window.

### Changed

- Scripts compile in-process with Roslyn instead of MSBuild — faster runs, with build output cached
  between runs of an unchanged script.
- Program-kind C# scripts are wrapped in a generated class, so `Main` may be static or not and
  return `void` or `Task`.
- Roslyn updated to 5.9, NuGet to 7.9, ICSharpCode.Decompiler to 11.1; `RunPad.Runtime` no longer
  depends on the System.Text.Json package.

### Fixed

- Unsaved work is safe: closing, renaming, moving or deleting a tab writes its changes first, and a
  failed write keeps the tab and its text.
- A file with invalid front matter opens as plain text and is never run with default settings.
- macOS debugging: launching under the debugger and breakpoints in Roslyn-compiled scripts.
- Results rendering after display scaling changes; font rendering in the editor.
- File tree errors on unreadable folders no longer crash the app.

## [0.2.0] — 2026-07-18

### Added

- **Visual Basic** scripts: compile, run and debug, with keyword-based folding.
- **Debugger** over the Debug Adapter Protocol, with conditional breakpoints and hit counts; badges
  and outlines for conditional and unverified breakpoints.
- **IntelliSense:** real Roslyn code fixes, automatic import of namespaces (including types from
  NuGet packages), completion icons, overload counts, override stubs, contextual keywords, type
  filtering inside generic arguments, and snippets.
- Formatting and navigation commands with keyboard shortcuts.
- **Command-line runner** (`RunPad.Cli`) for running `.rpad` files from a terminal.
- More `.Dump()` overloads and documented `DumpOptions`.
- Path macros in references, such as `$(CurrentQueryPath)`.
- File tree with New Folder and per-language icons; New RPad File for C# and Visual Basic.
- Save, Save As (Ctrl+Shift+S), confirmation before closing unsaved tabs, restoring open tabs on
  start, and a drop-down of all open tabs.
- A persistent build cache for compiled scripts.

### Changed

- The editor is built on a fork of AvaloniaEdit and AvaloniaEdit.TextMate.
- A shared base for every compiled .NET language host.
- C# scripts get the SDK's implicit usings in both the compiler and IntelliSense.

### Fixed

- Stale output after a failed build; debugger line offsets in Program scripts; duplicate app icon on
  Linux; completion races and accidental replacement of declaration names.

## [0.1.0] — 2026-07-05

### Added

- Avalonia 12 desktop app with a C# editor, syntax highlighting and themes.
- Running scripts and rendering `.Dump()` results as HTML tables.
- First C# IntelliSense: completion, signature help and diagnostics.
- First debugger integration with breakpoints.
- The `.rpad` file format: Markdown with YAML front matter and one runnable code block.
- A scripts folder shown as a file tree that follows changes on disk.
- Preferences, keyboard shortcuts, logs and the app icon.

## [0.0.0] — 2024-04-30

- The project started as **DotPad**: an Avalonia desktop scratchpad for C# with a code editor
  based on AvaloniaEdit and an HTML renderer for results.

## Before that

The first plan was to extend RoslynPad rather than start from scratch: a
[fork of RoslynPad](https://github.com/svncore/roslynpad) was meant to gain a debugger and the
other features RunPad has today. The work in the fork, in April 2024, prepared the ground:

- removed the Windows-only WPF front end (its editor, dialogs and glyphs), keeping only the
  cross-platform Avalonia one;
- dropped support for old .NET SDKs and added detection of the installed SDKs;
- removed problematic parts, refactored, and moved shared helpers into a utilities project.

Even this groundwork showed how large the rest of the changes would be — the debugger and the other
features had not been started yet — so writing a new application from scratch turned out to be the
better choice. RunPad began as DotPad two days after the last commit to the fork.

[0.5.0]: https://github.com/tervforge/invoklet/releases/tag/v0.5.0
[0.4.2]: https://github.com/tervforge/invoklet/releases/tag/v0.4.2
[0.4.1]: https://github.com/tervforge/invoklet/releases/tag/v0.4.1
[0.4.0]: https://github.com/tervforge/invoklet/releases/tag/v0.4.0
[0.3.0]: https://github.com/tervforge/invoklet/releases/tag/v0.3.0
[0.2.0]: https://github.com/tervforge/invoklet/releases/tag/v0.2.0

[0.6.0]: https://github.com/tervforge/invoklet/releases/tag/v0.6.0

[0.7.0]: https://github.com/tervforge/invoklet/releases/tag/v0.7.0

[0.8.0]: https://github.com/tervforge/invoklet/releases/tag/v0.8.0

[0.9.0]: https://github.com/tervforge/invoklet/releases/tag/v0.9.0

[0.9.1]: https://github.com/tervforge/invoklet/releases/tag/v0.9.1

[0.9.2]: https://github.com/tervforge/invoklet/releases/tag/v0.9.2

[0.9.3]: https://github.com/tervforge/invoklet/releases/tag/v0.9.3
[0.9.4]: https://github.com/tervforge/invoklet/releases/tag/v0.9.4

[0.10.0]: https://github.com/tervforge/invoklet/releases/tag/v0.10.0
[0.10.1]: https://github.com/tervforge/invoklet/releases/tag/v0.10.1
[0.10.2]: https://github.com/tervforge/invoklet/releases/tag/v0.10.2
[0.10.3]: https://github.com/tervforge/invoklet/releases/tag/v0.10.3
[0.10.5]: https://github.com/tervforge/invoklet/releases/tag/v0.10.5
[0.11.0]: https://github.com/tervforge/invoklet/releases/tag/v0.11.0
[0.11.1]: https://github.com/tervforge/invoklet/releases/tag/v0.11.1
[0.11.2]: https://github.com/tervforge/invoklet/releases/tag/v0.11.2
[0.11.4]: https://github.com/tervforge/invoklet/releases/tag/v0.11.4
[0.11.5]: https://github.com/tervforge/invoklet/releases/tag/v0.11.5
[0.10.4]: https://github.com/tervforge/invoklet/releases/tag/v0.10.4
[0.9.5]: https://github.com/tervforge/invoklet/releases/tag/v0.9.5
[0.11.6]: https://github.com/tervforge/invoklet/releases/tag/v0.11.6
[0.11.7]: https://github.com/tervforge/invoklet/releases/tag/v0.11.7
[0.11.8]: https://github.com/tervforge/invoklet/releases/tag/v0.11.8
[0.11.9]: https://github.com/tervforge/invoklet/releases/tag/v0.11.9
[0.12.0]: https://github.com/tervforge/invoklet/releases/tag/v0.12.0
[0.12.1]: https://github.com/tervforge/invoklet/releases/tag/v0.12.1
[0.12.2]: https://github.com/tervforge/invoklet/releases/tag/v0.12.2
[0.14.0]: https://github.com/tervforge/invoklet/releases/tag/v0.14.0
[0.13.0]: https://github.com/tervforge/invoklet/releases/tag/v0.13.0
[0.14.1]: https://github.com/tervforge/invoklet/releases/tag/v0.14.1
[0.15.1]: https://github.com/tervforge/invoklet/releases/tag/v0.15.1
[0.14.3]: https://github.com/tervforge/invoklet/releases/tag/v0.14.3
[0.14.2]: https://github.com/tervforge/invoklet/releases/tag/v0.14.2
[0.15.2]: https://github.com/tervforge/invoklet/releases/tag/v0.15.2
[0.15.3]: https://github.com/tervforge/invoklet/releases/tag/v0.15.3
