use std::collections::BTreeMap;
use std::slice;
use std::str;

use naga::back::hlsl::{self, BindTarget, ShaderModel};
use naga::front::glsl;
use naga::valid::{Capabilities, ValidationFlags, Validator};
use naga::{ResourceBinding, ShaderStage};

/// Translates a GLSL 450 fragment shader into SM 5.0 HLSL.
/// Returns 0 on success with an allocated HLSL buffer, or negative with an allocated error buffer.
/// Free any non-null output buffer via ifcl_free_buf.
#[no_mangle]
pub unsafe extern "C" fn ifcl_glsl_to_hlsl(
    src_ptr: *const u8,
    src_len: usize,
    out_ptr: *mut *mut u8,
    out_len: *mut usize,
) -> i32 {
    if !out_ptr.is_null() {
        *out_ptr = std::ptr::null_mut();
    }
    if !out_len.is_null() {
        *out_len = 0;
    }
    if src_ptr.is_null() {
        write_alloc(b"null shader source", out_ptr, out_len);
        return -1;
    }

    let bytes = slice::from_raw_parts(src_ptr, src_len);
    let source = match str::from_utf8(bytes) {
        Ok(s) => s,
        Err(e) => {
            write_alloc(e.to_string().as_bytes(), out_ptr, out_len);
            return -2;
        }
    };

    match translate(source) {
        Ok(hlsl_src) => {
            write_alloc(hlsl_src.as_bytes(), out_ptr, out_len);
            0
        }
        Err(msg) => {
            write_alloc(msg.as_bytes(), out_ptr, out_len);
            -3
        }
    }
}

/// Frees a buffer previously allocated by ifcl_glsl_to_hlsl.
#[no_mangle]
pub unsafe extern "C" fn ifcl_free_buf(ptr: *mut u8, len: usize) {
    if !ptr.is_null() && len > 0 {
        let _ = Box::from_raw(std::ptr::slice_from_raw_parts_mut(ptr, len));
    }
}

unsafe fn write_alloc(data: &[u8], out_ptr: *mut *mut u8, out_len: *mut usize) {
    if !out_len.is_null() {
        *out_len = data.len();
    }
    if out_ptr.is_null() || data.is_empty() {
        return;
    }
    let boxed: Box<[u8]> = data.to_vec().into_boxed_slice();
    *out_ptr = Box::into_raw(boxed) as *mut u8;
}

fn translate(source: &str) -> Result<String, String> {
    let mut frontend = glsl::Frontend::default();
    let module = frontend
        .parse(&glsl::Options::from(ShaderStage::Fragment), source)
        .map_err(|errs| {
            errs.errors
                .iter()
                .map(|e| format!("{e}"))
                .collect::<Vec<_>>()
                .join("; ")
        })?;

    let info = Validator::new(ValidationFlags::all(), Capabilities::empty())
        .validate(&module)
        .map_err(|e| e.emit_to_string(source))?;

    let mut binding_map = BTreeMap::new();
    let target0 = BindTarget {
        space: 0,
        register: 0,
        binding_array_size: None,
    };
    binding_map.insert(ResourceBinding { group: 0, binding: 0 }, target0.clone());
    binding_map.insert(ResourceBinding { group: 0, binding: 1 }, target0.clone());
    binding_map.insert(ResourceBinding { group: 0, binding: 2 }, target0);

    let options = hlsl::Options {
        shader_model: ShaderModel::V5_0,
        binding_map,
        fake_missing_bindings: false,
        ..hlsl::Options::default()
    };

    let mut hlsl_out = String::new();
    let mut writer = hlsl::Writer::new(&mut hlsl_out, &options);
    writer
        .write(&module, &info, None)
        .map_err(|e| format!("{e}"))?;

    Ok(hlsl_out)
}
