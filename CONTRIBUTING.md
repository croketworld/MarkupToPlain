# Contributing to MarkupToPlain

1. Target `.NET 11` (`Directory.Build.props`) with `Nullable=enable`, `ImplicitUsings=disable`, `AnalysisLevel=latest-all`, and `TreatWarningsAsErrors=true`.
2. Manage all NuGet versions centrally in `Directory.Packages.props`.
3. Provide twin xUnit tests in `tests/` for every new format adapter or engine feature, including malformed/adversarial security cases.
4. Keep `FormatDescriptor.Status` (`Stable` vs `Partial`) honest and document declared subsets accurately.
5. Do not commit secrets, OAuth credentials, `bin/`, or `obj/`.
