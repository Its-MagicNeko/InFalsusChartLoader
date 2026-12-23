use std::collections::BTreeMap;
use std::slice;
use std::str;

use naga::back::hlsl::{self, BindTarget, ShaderModel};
use naga::front::glsl;
use naga::valid::{Capabilities, ValidationFlags, Validator};
use naga::{ResourceBinding, ShaderStage};

/// Translates a GLSL 450 fragment shader into SM 5.0 HLSL.
/// Returns 0 on success, 1 on buffer-too-small, or negative on compile error.
#[no_mangle]
pub unsafe extern "C" fn ifcl_glsl_to_hlsl(
    src_ptr: *const u8,
    src_len: usize,
    out_ptr: *mut u8,
    out_cap: usize,
    out_len: *mut usize,
    err_ptr: *mut u8,
    err_cap: usize,
    err_len: *mut usize,
) -> i32 {
    if !out_len.is_null() {
        *out_len = 0;
    }
    if !err_len.is_null() {
        *err_len = 0;
    }
    if src_ptr.is_null() {
        write_bytes(b"null shader source", err_ptr, err_cap, err_len);
        return -1;
    }

    let bytes = slice::from_raw_parts(src_ptr, src_len);
    let source = match str::from_utf8(bytes) {
        Ok(s) => s,
        Err(e) => {
            write_bytes(e.to_string().as_bytes(), err_ptr, err_cap, err_len);
            return -2;
        }
    };

    match translate(source) {
        Ok(hlsl_src) => {
            let out_bytes = hlsl_src.as_bytes();
            if !out_len.is_null() {
                *out_len = out_bytes.len();
            }
            if out_ptr.is_null() || out_bytes.len() > out_cap {
                return 1;
            }
            std::ptr::copy_nonoverlapping(out_bytes.as_ptr(), out_ptr, out_bytes.len());
            0
        }
        Err(msg) => {
            write_bytes(msg.as_bytes(), err_ptr, err_cap, err_len);
            -3
        }
    }
}

unsafe fn write_bytes(msg: &[u8], dst: *mut u8, cap: usize, len_out: *mut usize) {
    if !len_out.is_null() {
        *len_out = msg.len();
    }
    if dst.is_null() || cap == 0 {
        return;
    }
    let n = msg.len().min(cap);
    std::ptr::copy_nonoverlapping(msg.as_ptr(), dst, n);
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
