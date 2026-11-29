{#/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */#}

{#
// Template to call into rust. Used in several places.
// Variable names in `arg_list_decl` should match up with arg lists
// passed to rust via `lower_arg_list`
#}

{#
// Renders the body of the lambda passed to `RustCall`/`RustCallWithError`.
//
// `[ByRef] bytes` (`&[u8]`) and `[ByMutRef] bytes` (`&mut [u8]`) arguments cross the FFI as a
// borrowed `ForeignBytes` (pointer + length) rather than an owned `RustBuffer`, so the managed
// array has to stay pinned until the call returns. When such an argument is present we emit a
// statement body that pins it for the duration of the call; otherwise an expression body.
//
// `prefix` is a leading argument (a lowered `self`), or "" for free functions.
#}
{%- macro ffi_call_body(prefix, func) -%}
{%- if func.arguments()|has_borrowed_bytes %} {
    {%- call pin_borrowed_bytes(func) %}
    {% if func.ffi_func().return_type().is_some() %}return {% endif %}
    {%- call ffi_lib_call(prefix, func) %};
}
{%- else %}
    {% call ffi_lib_call(prefix, func) %}
{%- endif %}
{%- endmacro -%}

{#
// Pins every borrowed-bytes argument as `_fb_<name>`, which `lower_arg_list` passes on. Rust
// must not see a `&mut [u8]` overlap another borrow, and two `byte[]` arguments overlap exactly
// when they are the same non-empty array, so that is refused before the call.
#}
{%- macro pin_borrowed_bytes(func) %}
    {%- for arg in func.arguments() %}
    {%- if arg.is_borrowed_bytes() %}
    using var _fb_{{ arg.name() }} = new ForeignBytesPin({{ arg.name()|var_name }});
    {%- endif %}
    {%- endfor %}
    {%- for arg in func.arguments() %}
    {%- if arg.is_borrowed_bytes_mut() %}
    {%- for other in func.arguments() %}
    {%- if other.is_borrowed_bytes() && other.name() != arg.name() %}
    ForeignBytesPin.ThrowIfAliased({{ arg.name()|var_name }}, {{ other.name()|var_name }}, nameof({{ arg.name()|var_name }}), nameof({{ other.name()|var_name }}));
    {%- endif %}
    {%- endfor %}
    {%- endif %}
    {%- endfor %}
{%- endmacro %}

{%- macro ffi_lib_call(prefix, func) -%}
    _UniFFILib.{{ func.ffi_func().name() }}(
        {%- if prefix != "" %}{{ prefix }}, {% endif %}
        {%- call lower_arg_list(func) -%}{% if func.arguments().len() > 0 %},{% endif %} ref _status)
{%- endmacro -%}

{%- macro to_ffi_call(func) -%}
    {%- match func.throws_type() %}
    {%- when Some with (e) %}
    _UniffiHelpers.RustCallWithError({{ e|error_converter_name}}.INSTANCE,
    {%- else %}
    _UniffiHelpers.RustCall(
    {%- endmatch %} (ref UniffiRustCallStatus _status) =>
    {%- call ffi_call_body("", func) %}
)
{%- endmacro -%}

{%- macro to_ffi_call_with_prefix(prefix, func) %}
    {%- match func.throws_type() %}
    {%- when Some with (e) %}
    _UniffiHelpers.RustCallWithError({{ e|error_converter_name}}.INSTANCE,
    {%- else %}
    _UniffiHelpers.RustCall(
    {%- endmatch %} (ref UniffiRustCallStatus _status) =>
    {%- call ffi_call_body(prefix, func) %}
)
{%- endmacro -%}

{%- macro to_ffi_method_call(func) %}
    {%- match func.throws_type() %}
    {%- when Some with (e) %}
    _UniffiHelpers.RustCallWithError({{ e|error_converter_name}}.INSTANCE,
    {%- else %}
    _UniffiHelpers.RustCall(
    {%- endmatch %} (ref UniffiRustCallStatus _status) =>
    {%- call ffi_call_body("thisPtr", func) %}
)
{%- endmacro -%}

{%- macro to_ffi_value_method_call(self_lower_prefix, func) %}
    {%- match func.throws_type() %}
    {%- when Some with (e) %}
    _UniffiHelpers.RustCallWithError({{ e|error_converter_name}}.INSTANCE,
    {%- else %}
    _UniffiHelpers.RustCall(
    {%- endmatch %} (ref UniffiRustCallStatus _status) =>
    {%- call ffi_call_body(self_lower_prefix, func) %}
)
{%- endmacro -%}

{%- macro async_call(func, is_method) %}
    {%- if func.return_type().is_some() %}
    return {% endif %}await _UniFFIAsync.UniffiRustCallAsync(
        // Get rust future
        {%- if is_method %}
        CallWithPointer(thisPtr => {
            return _UniFFILib.{{ func.ffi_func().name()  }}(thisPtr{%- if func.arguments().len() > 0 %}, {% endif -%}{% call lower_arg_list(func) %});
        }),
        {%- else %}
        _UniFFILib.{{ func.ffi_func().name() }}({% call lower_arg_list(func) %}),
        {%- endif%}
        // Poll
        (ulong future, IntPtr continuation, ulong data) => _UniFFILib.{{ func.ffi_rust_future_poll(ci) }}(future, continuation, data),
        // Complete
        (ulong future, ref UniffiRustCallStatus status) => {
            {%- if func.return_type().is_some() %}
            return {% endif %}_UniFFILib.{{ func.ffi_rust_future_complete(ci) }}(future, ref status);
        },
        // Free
        (ulong future) => _UniFFILib.{{ func.ffi_rust_future_free(ci) }}(future),
        {%- match func.return_type() %}
        {%- when Some(return_type) %}
        // Lift
        (result) => {{ return_type|lift_fn }}(result),
        {% else %}
        {% endmatch -%}
        // Error
        {%- match func.throws_type() %}
        {%- when Some(e)  %}
        {{ e|error_converter_name }}.INSTANCE
        {%- when None %}
        NullCallStatusErrorHandler.INSTANCE
        {% endmatch %}
    );
{%- endmacro -%}

{%- macro async_value_method_call(self_lower_prefix, func) %}
    {%- if func.return_type().is_some() %}
    return {% endif %}await _UniFFIAsync.UniffiRustCallAsync(
        // Get rust future
        _UniFFILib.{{ func.ffi_func().name() }}({{ self_lower_prefix }}{%- if func.arguments().len() > 0 %}, {% endif -%}{% call lower_arg_list(func) %}),
        // Poll
        (ulong future, IntPtr continuation, ulong data) => _UniFFILib.{{ func.ffi_rust_future_poll(ci) }}(future, continuation, data),
        // Complete
        (ulong future, ref UniffiRustCallStatus status) => {
            {%- if func.return_type().is_some() %}
            return {% endif %}_UniFFILib.{{ func.ffi_rust_future_complete(ci) }}(future, ref status);
        },
        // Free
        (ulong future) => _UniFFILib.{{ func.ffi_rust_future_free(ci) }}(future),
        {%- match func.return_type() %}
        {%- when Some(return_type) %}
        // Lift
        (result) => {{ return_type|lift_fn }}(result),
        {% else %}
        {% endmatch -%}
        // Error
        {%- match func.throws_type() %}
        {%- when Some(e)  %}
        {{ e|error_converter_name }}.INSTANCE
        {%- when None %}
        NullCallStatusErrorHandler.INSTANCE
        {% endmatch %}
    );
{%- endmacro -%}

{%- macro lower_arg_list(func) %}
    {%- for arg in func.arguments() %}
        {%- if arg.is_borrowed_bytes() %}_fb_{{ arg.name() }}.Bytes
        {%- else %}{{ arg|lower_fn }}({{ arg.name()|var_name }})
        {%- endif %}
        {%- if !loop.last %}, {% endif %}
    {%- endfor %}
{%- endmacro -%}

{#-
// Arglist as used in C# declarations of methods, functions and constructors.
// Note the var_name and type_name filters.
-#}

{% macro arg_list_decl(func) %}
    {%- for arg in func.arguments() -%}
        {{ arg|type_name(ci) }} {{ arg.name()|var_name -}}
        {%- match arg.default_value() %}
        {%- when Some with(literal) %} = {{ literal|render_literal(arg, ci) }}
        {%- else %}
        {%- endmatch %}
        {%- if !loop.last %}, {% endif -%}
    {%- endfor %}
{%- endmacro %}

{#-
// Arglist as used in the _UniFFILib function declations.
// Note unfiltered name but ffi_type_name filters.
-#}
{%- macro arg_list_ffi_decl(func) %}
    {%- for arg in func.arguments() %}
        {{- arg.type_().borrow()|arg_type_name }} {{ arg.name()|var_name -}}{%- if !loop.last || func.has_rust_call_status_arg() -%},{%- endif -%}
    {%- endfor %}
    {%- if func.has_rust_call_status_arg() %}ref UniffiRustCallStatus _uniffi_out_err{% endif %}
{%- endmacro -%}

{%- macro ffi_return_type(func) %}
    {%- match func.return_type() %}
    {%- when Some(return_type) %}{{ return_type|ffi_type_name }}
    {%- when None %}{{ "void" }}
    {%- endmatch %}
{%- endmacro %}

// Macro for destroying fields
{%- macro destroy_fields(member, prefix) %}
    FFIObjectUtil.DisposeAll(
        {%- for field in member.fields() %}
            {{ prefix }}.{{ field.name()|property_name }}{% if !loop.last %},{% endif %}
        {%- endfor %});
{%- endmacro -%}

{%- macro method_throws_annotation(throwable_type) %}
    {%- match throwable_type -%}
    {%- when Some with (throwable) %}
    /// <exception cref="{{ throwable|type_name(ci) }}"></exception>
    {%- else -%}
    {%- endmatch %}
{%- endmacro %}

{%- macro docstring_value(maybe_docstring, indent_spaces) %}
{%- match maybe_docstring %}
{%- when Some(docstring) %}
{{ docstring|docstring(indent_spaces) }}
{%- else %}
{%- endmatch %}
{%- endmacro %}

{%- macro return_type(func) -%}
{%- if func.is_async() -%}
{%- match func.return_type() -%}
{%- when Some(return_type) -%}
Task<{{ return_type|type_name(ci) }}>
{%- when None -%}
Task
{%- endmatch -%}
{%- else -%}
{%- match func.return_type() -%}
{%- when Some(return_type) -%}
{{ return_type|type_name(ci) }}
{%- when None -%}
void
{%- endmatch -%}
{%- endif -%}
{%- endmacro -%}

{#
// Break the following cycle, where `Rectangle` case name shadow top level `Rectangle` type name.
// If param type name matches the enum name, prefix the param type name with top level namespace.
// https://github.com/NordSecurity/uniffi-bindgen-cs/issues/60
//     public record Rectangle(double @width, double @height) { }
//     public record Shape
//     {                    ____________
//                          ∨          ∧
//         public record Rectangle(Rectangle @s) : Shape { }
//         public record Ellipse(Ellipse @s) : Shape { }
//     }
#}
{%- macro enum_parameter_type_name(param_type_name, enum_name) %}
{%- if param_type_name == enum_name %}{{ config.namespace() }}.{{ param_type_name }}
{%- else %}{{ param_type_name }}
{%- endif %}
{%- endmacro %}

{#
// Break the following collision, where a field name after PascalCase conversion
// matches the variant record name (CS8866).
// https://github.com/nicktomlin/uniffi-bindgen-cs/issues/152
//     public record S(string S) : UdlEnum {}  // CS8866
//     public record S(string @S) : UdlEnum {} // OK — '@' prefix disambiguates
#}
{%- macro enum_field_name(field_name, variant_name) %}
{%- if field_name == variant_name %}{{ field_name }}Value
{%- else %}{{ field_name }}
{%- endif %}
{%- endmacro %}

{%- macro docstring(defn, indent_spaces) %}
{%- call docstring_value(defn.docstring(), indent_spaces) %}
{%- endmacro %}

{#
// Render methods for value types (records and enums).
// `self_lower_prefix` is the expression to lower `this` for FFI calls.
#}
{%- macro value_type_methods(methods, self_lower_prefix) %}
    {% for meth in methods -%}
    {%- call docstring(meth, 4) %}
    {%- call method_throws_annotation(meth.throws_type()) %}
    {%- if meth.is_async() %}
    public async {% call return_type(meth) %} {{ meth.name()|fn_name }}({%- call arg_list_decl(meth) -%}) {
        {%- call async_value_method_call(self_lower_prefix, meth) %}
    }
    {%- else %}

    {%- match meth.return_type() -%}
    {%- when Some with (return_type) %}
    public {{ return_type|type_name(ci) }} {{ meth.name()|fn_name }}({% call arg_list_decl(meth) %}) {
        return {{ return_type|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, meth) %});
    }

    {%- when None %}
    public void {{ meth.name()|fn_name }}({% call arg_list_decl(meth) %}) {
        {%- call to_ffi_value_method_call(self_lower_prefix, meth) %};
    }
    {% endmatch %}
    {% endif %}
    {% endfor %}
{%- endmacro %}

{#
// Render uniffi trait impls for value types (records and enums).
// `self_lower_prefix` is the expression to lower `this` for FFI calls.
// Display is preferred over Debug for ToString().
#}
{%- macro value_type_uniffi_traits(uniffi_trait_methods, self_lower_prefix) %}
    {%- if uniffi_trait_methods.display_fmt.is_some() %}
    {%- match uniffi_trait_methods.display_fmt %}
    {%- when Some(fmt) %}
    public override string ToString() {
        return {{ Type::String.borrow()|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, fmt) %});
    }
    {%- when None %}
    {%- endmatch %}
    {%- else %}
    {%- match uniffi_trait_methods.debug_fmt %}
    {%- when Some(fmt) %}
    public override string ToString() {
        return {{ Type::String.borrow()|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, fmt) %});
    }
    {%- when None %}
    {%- endmatch %}
    {%- endif %}
    {%- match uniffi_trait_methods.eq_eq %}
    {%- when Some(eq) %}
    public virtual bool Equals({{ eq.object_name()|class_name(ci) }}? other) {
        if (other is null) return false;
        return {{ Type::Boolean.borrow()|lift_fn }}({%- call to_ffi_call_with_prefix(self_lower_prefix, eq) %});
    }
    public override int GetHashCode() {
        {%- match uniffi_trait_methods.hash_hash %}
        {%- when Some(hash) %}
        return (int){{ Type::UInt64.borrow()|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, hash) %});
        {%- when None %}
        // Eq is implemented but Hash is not exported — return 0 to satisfy the Equals/GetHashCode contract
        // (equal objects must have equal hashes). This is correct but degrades hash-collection performance.
        return 0;
        {%- endmatch %}
    }
    {%- when None %}
    {%- endmatch %}
{%- endmacro %}

{#
// Render methods for flat enums as extension methods.
// `self_param_type` is the enum type name.
// `self_lower_prefix` is the pre-formatted expression to lower self for FFI calls.
#}
{%- macro flat_enum_extension_methods(methods, self_param_type, self_lower_prefix) %}
    {% for meth in methods -%}
    {%- call docstring(meth, 4) %}
    {%- call method_throws_annotation(meth.throws_type()) %}
    {%- if meth.is_async() %}
    public static async {% call return_type(meth) %} {{ meth.name()|fn_name }}(this {{ self_param_type }} self_{%- if meth.arguments().len() > 0 %}, {% endif -%}{%- call arg_list_decl(meth) -%}) {
        {%- call async_value_method_call(self_lower_prefix, meth) %}
    }
    {%- else %}

    {%- match meth.return_type() -%}
    {%- when Some with (return_type) %}
    public static {{ return_type|type_name(ci) }} {{ meth.name()|fn_name }}(this {{ self_param_type }} self_{%- if meth.arguments().len() > 0 %}, {% endif -%}{% call arg_list_decl(meth) %}) {
        return {{ return_type|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, meth) %});
    }

    {%- when None %}
    public static void {{ meth.name()|fn_name }}(this {{ self_param_type }} self_{%- if meth.arguments().len() > 0 %}, {% endif -%}{% call arg_list_decl(meth) %}) {
        {%- call to_ffi_value_method_call(self_lower_prefix, meth) %};
    }
    {% endmatch %}
    {% endif %}
    {% endfor %}
{%- endmacro %}

{#
// Render uniffi trait impls for flat enums as extension methods.
// `self_lower_prefix` is the pre-formatted expression to lower self for FFI calls.
#}
{%- macro flat_enum_uniffi_traits(uniffi_trait_methods, self_param_type, self_lower_prefix) %}
    {%- match uniffi_trait_methods.debug_fmt %}
    {%- when Some(fmt) %}
    public static string ToDebugString(this {{ self_param_type }} self_) {
        return {{ Type::String.borrow()|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, fmt) %});
    }
    {%- when None %}
    {%- endmatch %}
    {%- match uniffi_trait_methods.display_fmt %}
    {%- when Some(fmt) %}
    public static string ToDisplayString(this {{ self_param_type }} self_) {
        return {{ Type::String.borrow()|lift_fn }}({%- call to_ffi_value_method_call(self_lower_prefix, fmt) %});
    }
    {%- when None %}
    {%- endmatch %}
{%- endmacro %}