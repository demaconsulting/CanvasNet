## Context

### Verification Approach

`Context` is verified with unit tests in `ContextTests.cs`. Because `Context` depends only on .NET BCL types
(`Console`, `StreamWriter`), no mocking or test doubles are required. The tests call `Context.Create` with
controlled argument arrays, inspect the resulting properties and exit codes, and verify what is written to
captured console streams and temporary log files.

### Test Environment

N/A - standard test environment. The tests belong to the "Sequential" collection because they redirect the
console.

### Acceptance Criteria

- All unit tests pass with zero failures.
- Every global option sets its property, in any position, and is removed with its value from the command
  arguments.
- The command name and command arguments are captured as specified.
- `ArgumentException` is thrown for unknown options before the command name and for malformed global options.
- `ExitCode` is 1 after `WriteError` and 0 otherwise; silent mode suppresses console output but not the log file.

### Test Scenarios

**Context_Create_NoArguments_ReturnsDefaultContext**: an empty command line gives all flags off, no results
file, heading depth 1, no command, no command arguments, and exit code 0.

**Context_Create_VersionFlag_SetsVersionTrue**, **Context_Create_ShortVersionFlag_SetsVersionTrue**,
**Context_Create_HelpFlag_SetsHelpTrue**, **Context_Create_ShortHelpFlag_H_SetsHelpTrue**,
**Context_Create_ShortHelpFlag_Question_SetsHelpTrue**, **Context_Create_SilentFlag_SetsSilentTrue**, and
**Context_Create_ValidateFlag_SetsValidateTrue**: each flag sets its property; the version flag is not mistaken
for a command.

**Context_Create_JsonFlag_SetsJsonTrue** and **Context_Create_JsonFlagAfterCommand_IsHonoredAndRemovedFromArguments**:
`--json` sets the property and is not a command; after the command name it is honored and removed from the command
arguments, which keep their order.

**Context_Create_ResultsFlag_SetsResultsFile** and **Context_Create_ResultAliasFlag_SetsResultsFile**: both
spellings capture the results file.

**Context_Create_LogFlag_OpensLogFile**: a silent context with `--log` writes a line to the log file only.

**Context_Create_DepthFlag_SetsHeadingDepth** and **Context_Create_NoDepthFlag_ReturnsDefaultHeadingDepth**:
`--depth 3` gives 3; the default is 1.

**Context_Create_CommandName_CapturesCommand**: `render` is the command with no arguments.

**Context_Create_NoCommand_CommandIsNull**: only global options (with values) leave the command null.

**Context_Create_CommandWithArguments_PassesArgumentsInOrder**: tokens after the command, including option-like
tokens and their values, are kept in order.

**Context_Create_UnknownOptionAfterCommand_PassesThroughToCommand**: options unknown to the global parser after
the command are passed through, not rejected.

**Context_Create_GlobalFlagAfterCommand_IsHonored**: `--silent` and `--help` after the command are consumed
and not passed on.

**Context_Create_GlobalFlagBetweenCommandArguments_IsRemovedFromArguments**: `--depth 4` between command
arguments is consumed with its value and the other tokens keep their order.

**Context_Create_OptionValueBeforeCommand_IsNotTheCommand**: in `--results out.trx info` the value belongs to
the option and the command is `info`.

**Context_Create_UnknownArgument_ThrowsArgumentException**: an unknown option before the command throws with
the message `Unsupported argument '--unknown'`.

**Context_Create_LogFlag_WithoutValue_ThrowsArgumentException**,
**Context_Create_ResultsFlag_WithoutValue_ThrowsArgumentException**,
**Context_Create_ResultAliasFlag_WithoutValue_ThrowsArgumentException**, and
**Context_Create_DepthFlag_WithoutValue_ThrowsArgumentException**: a missing option value throws
`ArgumentException`.

**Context_Create_DepthFlag_NonIntegerValue_ThrowsArgumentException**,
**Context_Create_DepthFlag_ZeroValue_ThrowsArgumentException**, and
**Context_Create_DepthFlag_ExceedsMaxValue_ThrowsArgumentException**: depth values that are not integers, below
1, or above 6 throw `ArgumentException`.

**Context_Create_NullArguments_ThrowsArgumentNullException**: a null argument array throws.

**Context_Create_LogFlag_InvalidPath_ThrowsInvalidOperationException**: a log file whose folder is an existing file
throws `InvalidOperationException` naming the file.

**Context_WriteLine_NotSilent_WritesToConsole** and **Context_WriteLine_Silent_DoesNotWriteToConsole**: output
goes to standard output only, and nothing is written when silent.

**Context_WriteJson_Silent_WritesToConsoleAndLog**: with `--silent --log`, a JSON document is still written to
standard output and to the log file, because a JSON document is data, not chatter.

**Context_WriteError_NotSilent_WritesToConsole** and **Context_WriteError_Silent_DoesNotWriteToConsole**: errors
go to standard error only, and nothing is written when silent.

**Context_WriteWarning_NotSilent_WritesToConsoleWithoutError**: a warning goes to standard error only and the exit
code stays 0.

**Context_WriteWarning_SilentWithLog_WritesOnlyToLogFile**: a silent context writes nothing to standard error, but the
warning reaches the log file.

**Context_WriteDiagnostics_NotJson_WritesNotesAndEchoToStandardError**: an echo line is written as given, a warning as
`Warning: <code>: <message>`, and an unsupported note with an origin and a page as
`Unsupported: <code>: <message> (deck.pptx, page 2)`, in that order, on standard error only, with exit code 0.

**Context_WriteDiagnostics_InfoNote_IsPrefixedInfo**: a `vega-lite-info` note of the severity `info` is written as the
one line `Info: vega-lite-info: <message>` on standard error only (not as a warning), with exit code 0.

**Context_EscapeControlCharacters_BidirectionalControl_IsEscaped**: each of the twelve characters with the Unicode
`Bidirectional_Control` property (U+061C, U+200E, U+200F, U+202A to U+202E, and U+2066 to U+2069) is written as
`\uXXXX`.

**Context_WriteDiagnostics_JsonOrSilent_WritesNothing**: with `--json` or `--silent` nothing is written to either
stream.

**Context_WriteDiagnostics_ControlCharacters_AreEscaped** and
**RenderCommand_Run_ScadEchoWithEscape_IsEscapedOnStandardErrorOnly**: an echo line with ESC, a message with NUL, a
bidirectional override, and a tab, and an origin with a C1 control, are written with `\u001b`, `\u0000`, `\u202e`,
`\t`, and `\u0085`, and standard error holds none of the raw characters while a backslash and `é` are unchanged; a
model that echoes a raw ESC shows `\u001b` on standard error and the unchanged ESC in the `echo` of the `--json`
result.

**Context_WriteDiagnostics_ManyNotes_WritesLimitAndCountsTheRest**: with five more notes and echo lines than the limit
of 20, exactly 20 of each are written, followed by `... and 5 more echo lines (use --json for all)` and
`... and 5 more diagnostics (use --json for all)`.

**Context_WriteError_SetsErrorExitCode**: after `WriteError` the exit code is 1 even when the message was
suppressed.

**Context_WriteError_WritesToLogFile**: a silent context's error still reaches the log file.

**Context_Create_LogFlag_MissingFolder_CreatesFolderAndLogFile**: a log file two missing folder levels deep is written
after its folders are created (by FileScope's `Scope.CreateOrReplace`, which also replaces a log file that is there).

**Context_Create_ValueOptionFollowedByGlobalOption_ThrowsArgumentException**: `--log`, `--results`, `--result`, and
`--depth` followed by another global option (`--silent`, `--json`, `-v`, `--help`) throw an `ArgumentException`
whose message reports the missing value and that has no parameter name.

**Context_Create_ResultsValueStartingWithDash_IsAccepted**: a results file name that starts with a dash and is not an
option of the tool is accepted as the value.

**Context_Create_ValueOptionRepeated_ThrowsArgumentException**: `--depth`, `--log`, and `--results` given twice (also
as `--results` and `--result`) throw an `ArgumentException` `Option '<name>' was given more than once.`, as a command
option does.

**Context_Create_GlobalOptionAmongCommandArguments_RecordsItsPlace**: for `--silent render in.png -o --json --depth 2
out.png --validate` the command arguments are `in.png -o out.png` (a `CommandArgumentList`), and the first global
option removed in front of each argument is recorded (`--json` before `out.png`, `--validate` after it); the global
option before the command name is not.
