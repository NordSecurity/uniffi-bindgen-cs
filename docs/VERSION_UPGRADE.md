# Upgrading upstream version

## C ABI

Check that C ABI still matches between C# and Rust code. This includes
`FfiConverter*` types (`List`, `Map`, `Duration`, etc..), FFI types generated for
functions in `NamespaceLibraryTemplate.cs`.

- C# structs annotated with `StructLayout`.
    - [`RustBuffer`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi/rustbuffer.rs#L53)
    - [`RustCallStatus`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi/rustcalls.rs#L43)
    - [`ForeignBytes`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi/foreignbytes.rs#L26),
      and [`ForeignBytesMut`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi/foreignbytes.rs#L115),
      which `&mut [u8]` arguments cross as and which shares its layout

- C# delegates annotated with `UnmanagedFunctionPointer` (callback vtable slots, future
  callbacks). They are rendered from the `ComponentInterface`'s FFI definitions in
  `NamespaceLibraryTemplate.cs` and `Async.cs`, so compare those templates with the FFI
  definitions upstream derives.

- `FfiConverter*` types.
    - [`CallbackInterfaceRuntime.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi/handle.rs#L22)
    - [`DurationHelper.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi_converter_impls.rs#L228)
    - [`EnumTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_macros/src/enum_.rs#L170)
    - [`ErrorTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_macros/src/error.rs#L55)
    - [`MapTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi_converter_impls.rs#L383)
    - [`OptionalTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi_converter_impls.rs#L254)
    - [`SequenceTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi_converter_impls.rs#L338)
    - [`TimestampHelper.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_core/src/ffi_converter_impls.rs#L183)

- FFI types generated for functions in [`NamespaceLibraryTemplate.cs`](https://github.com/mozilla/uniffi-rs/blob/v0.33.0/uniffi_bindgen/src/scaffolding/mod.rs#L51).

## Generator API

The generator drives `uniffi_bindgen` through `BindgenLoader` (`bindgen/src/lib.rs`). Read the
upstream changelog's sections for users of `uniffi-bindgen` as a crate and for external bindings
authors, and compare with how upstream's Kotlin generator
(`uniffi_bindgen/src/bindings/kotlin/mod.rs`) uses `BindgenLoader`.
