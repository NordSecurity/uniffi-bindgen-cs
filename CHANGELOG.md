### v0.13.0+v0.33.0
- **BREAKING** Upgrade to [UniFFI 0.33.0](https://mozilla.github.io/uniffi-rs/latest/Upgrading.html)
  - The contract version moved to 33, so bindings built with 0.12.x will not load a library built
    with 0.33.x (and vice versa)
  - The generator now drives `uniffi_bindgen` through `BindgenLoader`, since 0.33 removed the
    library-mode API it used. A source that is neither a `.udl` file nor `src:<crate>` is read as a
    library, so `--library` is no longer needed (it is still accepted), and `--crate` no longer
    requires it
  - The public `ConfigRoot` and `ConfigBindings` types are removed; read `[bindings.csharp]` into
    `gen_cs::Config` instead
- Add support for `[ByMutRef] bytes` / `&mut [u8]` arguments: the C# `byte[]` is pinned and lent to
  Rust as `ForeignBytes`, so Rust writes into it with no copy in either direction
- Add support for remote traits (`#[uniffi::export(remote)]`, `[Trait, Remote]`), which only Rust
  can implement
- A `&mut [u8]` argument that is the same non-empty array as another bytes argument of the call
  throws `ArgumentException`, since Rust may not see the two borrows overlap
- Add `src:<crate>` sources, which generate bindings from Rust sources without building the crate
  (UniFFI's experimental `uniffi_parse_rs`), with `--features`, `--all-features`,
  `--no-default-features`, `--target` and `--metadata-no-deps`. API checksums are not checked at
  startup for bindings generated this way
- `--config` also accepts a UniFFI global config file (`[defaults]`, `[crates.<name>]`,
  `[crate-roots]`); a `uniffi.toml`-style file is still merged over every crate's config

### v0.12.0+v0.32.0
- **BREAKING** Upgrade to [UniFFI 0.32.0](https://mozilla.github.io/uniffi-rs/latest/Upgrading.html)
  - `[ByRef] bytes` / `&[u8]` arguments now cross the FFI as a borrowed `ForeignBytes` (pointer +
    length) instead of an owned `RustBuffer`. Rust and bindings must be rebuilt together; UDL-defined
    functions whose Rust implementation takes `&Vec<u8>` must change to `&[u8]`
  - Method checksums changed upstream, so bindings built with 0.11.x will not load a library built
    with 0.32.x (and vice versa)
- Add zero-copy lowering for `[ByRef] bytes` / `&[u8]` arguments — the C# `byte[]` is pinned with a
  `GCHandle` for the duration of the call and passed to Rust as `ForeignBytes`, with no intermediate
  copy. Supported for free functions, methods, and fallible calls (async is not supported upstream)
- Add support for `HashSet<T>` (`Type::Set`), generated as a C# `HashSet<T>` with a
  `FfiConverterHashSet*` converter
- Add support for recursive enums and records — `Box<T>` is transparent to the bindings, so cyclic
  types such as `enum Tree { Leaf { .. }, Node { left: Box<Tree>, right: Box<Tree> } }` generate
  naturally in C#
- Add `exclude` configuration option under `[bindings.csharp]` to omit functions, types, methods,
  and constructors from the generated bindings

### v0.11.1+v0.31.0
- Lift, lower, read and write strings without intermediate `byte[]` copies. UTF-8 is decoded/encoded directly against `RustBuffer` memory on all target frameworks

### v0.11.0+v0.31.0
- **BREAKING** Upgrade to [UniFFI 0.31.0](https://mozilla.github.io/uniffi-rs/latest/Upgrading.html)
  - Removed `--lib-file` CLI argument (library files are now auto-detected)
  - Updated `CrateConfigSupplier` to use new `from_cargo_metadata_command` API
  - Removed direct `cargo_metadata` dependency (now provided transitively by `uniffi_bindgen`)
  - Method checksums no longer include the self type (must rebuild both Rust and bindings together)
- **BREAKING** Use PascalCase for record property names — generated record properties are now `FirstName` instead of `first_name`; any consumer code referencing record fields by their Rust-style name will require updates
- **BREAKING** `#[repr(u64)]` enum discriminants above `i64::MAX` now emit the correct unsigned literal (e.g., `0x8000_0000_0000_0000UL`); previously these were emitted incorrectly as signed values
- Add support for renaming types, fields, variants, methods via TOML configuration under `[bindings.csharp.rename]`
- Add support for external types via `[bindings.csharp.external_packages]` configuration
- Add `omit_checksums` configuration option to skip API checksum verification at startup
- Add `#[repr(T)]` discriminant support for enums — generated C# enums use the Rust repr type as their underlying type (e.g., `enum Foo : uint`)
- Add `LibraryImport` / `DllImport` conditional compilation — `NET8_0_OR_GREATER` targets use `[LibraryImport]` (source-generated P/Invoke), older targets fall back to `[DllImport]`
- Add uniffi trait method support for records (ToString, Equals, GetHashCode via Debug/Display, Eq, Hash exports)
- Add uniffi trait method support for enums, including extension methods for flat enum traits (ToDebugString, ToDisplayString)
- Add support for regular methods and async methods on records and enums
- Add `UniffiClone` vtable entry for callback interfaces — enables Rust to clone a C# callback handle across threads
- Fix async foreign-future TOCTOU race — handle insertion and dropped-callback struct write now happen synchronously before `Task.Run` is scheduled, closing the window where Rust could drop the future before C# registered it
- Fix managed exceptions escaping across the P/Invoke boundary in generated callback interfaces — error-type `Lower()` and the `UniffiClone` handle accessor now fall back to `UNEXPECTED_ERROR` / an invalid handle instead of crossing into Rust
- Fix async callback futures left permanently suspended — the foreign-future completion callback is now invoked exactly once on every path (success, error, cancellation, missing handle) and the `CancellationTokenSource` lifetime is scoped to the worker task
- Fix invalid `Dispose()` generated for error enums with unnamed (tuple-style) object-type fields — positional field names are now emitted (previously produced CS1001)
- Fix CS0542 method-name collision — methods whose PascalCase name matches their enclosing class name are renamed to `{Name}ClassMethod` in the generated output
- Fix jagged-array allocation — nested sequence types now emit `new T[length][]` instead of the invalid `new T[][length]`
- Fix enum variant field-name collision (CS8866) — variant field names that conflict with the variant's own type name are disambiguated in the generated output
- Rewrite `ConcurrentHandleMap` as a lock-free structure using `ConcurrentDictionary` and `Interlocked`
- Migrate test suite to xUnit v3 and Microsoft.Testing.Platform (MTP)
- **BREAKING** Upgrade to [UniFFI 0.30.0](https://mozilla.github.io/uniffi-rs/latest/Upgrading.html)
  - Object handles now use `ulong` (u64) instead of `IntPtr` due to UniFFI's change from pointer-based handles to explicit u64 values in the FFI interface
  - Updated to handle new DefaultValue API for method parameters and record fields
  - Adapted to removal of `uniffi_bindgen::backend` module (types now in `uniffi_bindgen::interface`)

### v0.10.0+v0.29.4
- **BREAKING** Upgrade to [uniFFI 0.29.4](https://mozilla.github.io/uniffi-rs/latest/Upgrading.html) [#124](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/124)
- **BREAKING** Use Arrays instead of Lists for sequence collections [#137](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/137)
- Add support csharpier 1.0.0 [#116](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/116)
- Improve read/write operations [#131](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/131)
- Improve objects disposal [#128](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/128)
- Allow config file to be specified alongside --library [#119](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/119)

### v0.9.1+v0.28.3
- Add calling convention cdecl to DllImport
- User type "String" shadows native type System.String [#110](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/110)

### v0.9.0+v0.28.3
- **BREAKING** Update to a newer version of uniffi-rs
- **NEW**: Traits/WithForeign
- **NEW**: Objects as errors
- **NEW**: Async traits

### v0.8.4+v0.25.0

- **NEW**: Implement async methods [#101](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/101)
- Fix enums/errors case names shadowing parameters to top level type names [#95](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/95)
- Ensure type names are generated uniformly independent of capitalization [#103](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/103)
- Implement Eq and Hash trait methods [#97](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/97)
- Fix empty struct [#94](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/94)
- Fix error type named "Error" [#93](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/93)

### v0.8.3+v0.25.0

- **IMPORTANT**: Fix short-lived callback lifetimes [#79](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/79)
- Fix xml doc generation for fields in a record (#87)

### v0.8.2+v0.25.0

- Update C# callback syntax to work on iOS [#84](https://github.com/NordSecurity/uniffi-bindgen-cs/issues/84)

### v0.8.1+v0.25.0

- Add a configuration option `null_string_to_empty` to convert non-optional null strings to empty strings

### v0.8.0+v0.25.0

- **BREAKING**: Change default access modifier from `public` to `internal` for "exported" uniffi symbols
- Fix incorrect ordering of record fields with default values
- Make generated bindings compatible with .NET framework `4.8`
- `uniffi-bindgen-cs` will format generated bindings using csharpier, if it's installed
- Prefix generated bindings file with `// <auto-generated/>`

----

### v0.7.0+v0.25.0

- **BREAKING**: Emit `byte[]` instead of `List<byte>` for `bytes` type [#53](https://github.com/NordSecurity/uniffi-bindgen-cs/pull/53).

----

### v0.6.0+v0.25.0

- **BREAKING**: Update to uniffi v0.25.0.
- Implement Display trait method for objects. Override ToString() C# object method.

----

### v0.5.1+v0.24.0

- Bump to correct crate version.

### v0.5.0+v0.24.0

- **BREAKING**: Update uniffi to 0.24.
- **BREAKING**: Remove `package` configuration option, use `namespace` instead.
- Implement `bytes` type.
- Implement `--library` command line option.
- Default config file to `uniffi.toml` in crate root, if no config file is specified in
    command line options.

----

### v0.4.1+v0.23.0

- Bump to correct crate version.

### v0.4.0+v0.23.0

- **BREAKING**: Emit flat enum variants using `PascalCase` instead of `SCREAMING_SNAKE_CASE`.
- Lowercase numeric types in generated bindings code.

----

### v0.3.0, v0.3.1

This is a version somewhere between 0.23.0 and 0.24.0. This was supposed to be a temporary stepping
stone for the actual 0.24.0 version, but ended up never being actually used (at least by us). It
is reverted in main branch. Use v0.2.0 instead.

- **DO NOT USE, UNFINISHED**

----

### v0.2.4+v0.23.0

- Fix missing imports when ImplicitUsings is not enabled.
- Allow configuration of global methods class name (uniffi.toml: global_methods_class_name).

### v0.2.3+v0.23.0

- Fix 0.2 release to be compatible with mozilla/uniffi-rs 0.23.0 after docstring changes.

### v0.2.2+v0.23.0

- Implement docstrings.

### v0.2.1+v0.23.0

- Add `namespace` configuration option to `uniffi.toml`.

### v0.2.0+v0.23.0

- **BREAKING**: Update uniffi to 0.23.0.
- Allow `uniffi-bindgen-cs` to be used as a library.

----
