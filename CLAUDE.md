# OSDP-Bench Development Guidelines

## Language Server
- **csharp-ls** is configured for this project - use the LSP tool for code intelligence features:
  - `goToDefinition` - Find where a symbol is defined
  - `findReferences` - Find all references to a symbol
  - `hover` - Get type info and documentation
  - `documentSymbol` - Get all symbols in a file
  - `workspaceSymbol` - Search for symbols across the workspace

## References
- OSDP.Net source code: https://github.com/bytedreamer/OSDP.Net

## Build Commands
- Build solution: `dotnet build OSDP-Bench.sln`
- Build a specific project: `dotnet build src/Core/Core.csproj`
- Build release version: `dotnet build -c Release OSDP-Bench.sln`

## Test Commands
- Run all tests: `dotnet test test/Core.Tests/Core.Tests.csproj`
- Run single test class: `dotnet test test/Core.Tests/Core.Tests.csproj --filter "FullyQualifiedName~ConnectViewModelTests"`
- Run specific test: `dotnet test test/Core.Tests/Core.Tests.csproj --filter "Name=ConnectViewModel_InitializedAvailableBaudRates"`
- Run with code coverage: `dotnet test test/Core.Tests/Core.Tests.csproj --collect:"XPlat Code Coverage"`

## Resource Management
- Check resource usage: `pwsh scripts/check_resource_usage.ps1`
- The script analyzes unused resource strings and missing definitions across all language files
- Provides detailed reports with resource values and comments for cleanup decisions

## Localization
- **Do not manually translate resource strings** - Translations are handled by a separate automated service
- Only add new resource strings to the main `Resources.resx` file with English values
- The automated translation service will populate the language-specific `.resx` files (de, es, fr, ja, zh)

## Branching Strategy
- **Trunk-based development** - All work happens on the `main` branch
- Small, frequent commits directly to `main`
- Tag-based releases (`v1.2.3`) trigger packaging pipeline
- Short-lived feature branches are acceptable for multi-day work

## Code Inspection
The CI pipeline uses JetBrains ReSharper command-line tools to enforce code quality. Builds fail on any warnings.

### Setup
```bash
dotnet tool install -g JetBrains.ReSharper.GlobalTools
```

### Run Inspection
```bash
jb inspectcode OSDP-Bench.sln -o=results.sarif
```

CI builds, tests and inspects on a self-hosted Linux agent (`ci/build.yml`, `ci/inspect.yml`); only the UI tests run on Windows. CI installs the latest ReSharper, so a new release can add warnings to code that hasn't changed. To reproduce the CI inspection on Linux (e.g. WSL):
```bash
dotnet build OSDP-Bench.sln -c Release -p:EnableWindowsTargeting=true
jb inspectcode OSDP-Bench.sln --no-build --properties:EnableWindowsTargeting=true -o=results.sarif
```
Without `EnableWindowsTargeting` the WPF projects don't resolve on Linux and inspection reports thousands of errors.

### Review Results
```powershell
# Parse SARIF and display issues
$sarif = Get-Content results.sarif | ConvertFrom-Json
foreach ($result in $sarif.runs[0].results) {
    $level = $result.level
    $message = $result.message.text
    $file = $result.locations[0].physicalLocation.artifactLocation.uri -replace 'file:///', ''
    $line = $result.locations[0].physicalLocation.region.startLine
    Write-Host "$level : $($file):$line - $message"
}
```

To run this from bash, save the script to a file and execute with PowerShell:
```bash
pwsh -File scripts/parse-sarif.ps1
```

### Filter by Severity
```powershell
# Show only warnings (build-blocking issues)
$sarif = Get-Content results.sarif | ConvertFrom-Json
$sarif.runs[0].results | Where-Object { $_.level -eq 'warning' } | ForEach-Object {
    $file = $_.locations[0].physicalLocation.artifactLocation.uri -replace 'file:///', ''
    $line = $_.locations[0].physicalLocation.region.startLine
    Write-Host "warning : $($file):$line - $($_.message.text)"
}
```

### Common Issues
- Unused variables or parameters - use discards (`_`) or remove
- Redundant default parameter values - omit parameters that match defaults
- Missing null checks
- Inconsistent naming conventions
- Redundant code or casts

## Release Process
- Create a release: `pwsh scripts/release.ps1`
- The script automates the tag-based release workflow:
  - Validates working directory state (no uncommitted changes)
  - Ensures you're on the main branch
  - Checks that main has every Crowdin translation: when `l10n_main` has commits main doesn't, merge its "New Crowdin updates" pull request first (the script shows it). An interactive run can choose to release without them; a `-Yes` run stops
  - Prompts for new version number (semantic versioning)
  - Updates `VersionPrefix` in `Directory.Build.props`
  - Commits the version change
  - Creates version tag (`vX.Y.Z`)
  - Pushes commit and tag to trigger release pipeline
  - Opens a draft GitHub release for the tag
- Release notes:
  - The script writes a starter file listing the commits since the last tag and opens it in your Git editor
  - Rewrite it into user-facing notes — lead with a paragraph on what the release is about, then group details under `### New`, `### Changes` or `### Fixes`
  - Follow the style of [OSDP.Net releases](https://github.com/Z-bit-Systems-LLC/OSDP.Net/releases)
  - Anything inside an HTML comment is stripped before the release is created
  - Pass `-NotesFile <path>` to supply notes that are already written and skip the editor
  - The release is created as a **draft** — nobody else can see it until it's published. Once the pipeline is green, publish it with `gh release edit vX.Y.Z --draft=false --latest`
  - Each run starts by listing releases still in draft and offering to publish them, oldest first
- Unattended releases (e.g. from Claude Code, where prompts can't be answered):
  `pwsh scripts/release.ps1 -Version X.Y.Z -NotesFile <path> -Yes`
  - `-Yes` answers yes to every prompt, including publishing leftover drafts, and requires `-Version` and `-NotesFile`. The one exception is unmerged Crowdin translations, where it stops instead
- The Azure DevOps pipeline will automatically:
  - Run build and tests
  - Run code inspection
  - Run the full UI test suite
- Requirements:
  - Must be on main branch
  - No uncommitted changes
  - Version must follow semantic versioning (e.g., 3.0.14)
  - GitHub CLI (`gh`) installed and authenticated (`gh auth login`)

## Code Style Guidelines
- Use C# 8.0+ features with async/await patterns for asynchronous operations
- Follow the MVVM design pattern for view models with ObservableObject and RelayCommand
- Use dependency injection for services
- Include XML documentation for public interfaces and methods
- Use PascalCase for class, method, and public property names
- Use _camelCase for private fields with an underscore prefix
- Implement defensive programming with null checks for constructor parameters
- Use standard exception handling with try/catch blocks around external operations
- Prefer async/await over direct Task management
- Organize files into clear namespaces (Core, Models, Services, ViewModels, etc.)
- Use meaningful variable names that reflect their purpose
- Keep methods focused and small with a single responsibility

## Shared UI Components

This project uses the [Guidelines](https://github.com/Z-bit-Systems-LLC/Guidelines) shared WPF library for design system components.

### Working with the Guidelines Submodule

**Initial clone (new developers):**
```bash
git clone --recursive https://github.com/Z-bit-Systems-LLC/OSDP-Bench.git
```

**Update Guidelines to latest version:**
```bash
git submodule update --remote lib/Guidelines
git add lib/Guidelines
git commit -m "Update Guidelines submodule to latest version"
```

**Making changes to Guidelines:**
If you need to modify the shared library:
1. Make changes in `lib/Guidelines/`
2. Test changes in OSDP-Bench (local project reference)
3. Commit and push in Guidelines repository
4. Update submodule reference in OSDP-Bench

### Design System Reference
See `lib/Guidelines/src/ZBitSystems.Wpf.UI/Styles/StyleGuide.md` for:
- Available styles and design tokens
- Standard components and layouts
- Theme-aware semantic colors
- Usage examples and best practices

## UI Style Guidelines
- **Always use standard styles** - Apply predefined styles from the design system instead of inline properties
- **Use design tokens for spacing** - Reference `{StaticResource Margin.Card}` instead of hardcoding values
- **Apply theme-aware semantic colors** - Use `{DynamicResource SemanticSuccessBrush}` for automatic light/dark theme support
- **Follow the style hierarchy** - Check the shared design system (Guidelines library) and LayoutTemplates.xaml before creating custom styles
- **Update existing code** - When modifying files, replace inline styling with standard styles
- **Create reusable patterns** - If you find yourself repeating XAML structures, consider adding a new style or template
- **Use WrapPanel for responsive layouts** - When controls should be horizontal on wide screens but wrap to vertical on narrow screens, use WrapPanel instead of fixed Grid layouts
- **Avoid Grid row collisions in responsive layouts** - When using code-behind `SizeChanged` handlers to reposition elements between Grid rows, ensure moved elements don't share a row with existing static content. Always verify that the target row is either empty or the static content is also relocated
- **Prefer dynamic resources for colors** - Use `{DynamicResource}` instead of `{StaticResource}` for colors to ensure theme compatibility

### Documentation References

**Shared Design System (Guidelines Library):**
- `lib/Guidelines/src/ZBitSystems.Wpf.UI/Styles/StyleGuide.md` - Complete style guide with design tokens, semantic colors, and component styles

**OSDP-Specific Styling:**
- `src/UI/Windows/Styles/LayoutTemplates.xaml` - Application-specific layout templates (connection status, page headers with activity indicators)
- `src/UI/Windows/Styles/ExampleImplementation.md` - OSDP-specific implementation examples and migration guide
