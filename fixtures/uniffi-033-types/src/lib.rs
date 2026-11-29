/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */

// Types introduced by uniffi-rs 0.33.0:
//   - `&mut [u8]` / `[ByMutRef] bytes` arguments, which travel as the same borrowed
//     `ForeignBytes` as `&[u8]`, so Rust writes straight into the pinned C# array.
//   - Remote traits: a trait from a crate that does not use UniFFI, implemented in Rust only.

use std::sync::{Arc, Mutex};

use remote_trait::Greeter;

#[derive(Debug, thiserror::Error, uniffi::Error)]
pub enum FillError {
    #[error("empty")]
    Empty,
}

#[uniffi::export]
pub fn fill_bytes(buf: &mut [u8], value: u8) {
    buf.fill(value);
}

#[uniffi::export]
pub fn reverse_bytes(buf: &mut [u8]) -> u32 {
    buf.reverse();
    buf.len() as u32
}

/// A mutable and a shared borrow in one call: both stay pinned, and only one is written.
#[uniffi::export]
pub fn copy_bytes(dst: &mut [u8], src: &[u8]) -> u32 {
    let n = dst.len().min(src.len());
    dst[..n].copy_from_slice(&src[..n]);
    n as u32
}

/// A fallible call, which takes the `RustCallWithError` path; it writes only when it succeeds.
#[uniffi::export]
pub fn increment_first(buf: &mut [u8]) -> Result<u8, FillError> {
    let first = buf.first_mut().ok_or(FillError::Empty)?;
    *first = first.wrapping_add(1);
    Ok(*first)
}

#[derive(Default, uniffi::Object)]
pub struct ByteSource {
    next: Mutex<u8>,
}

#[uniffi::export]
impl ByteSource {
    #[uniffi::constructor]
    pub fn new() -> Self {
        Self::default()
    }

    /// A method, which takes the `thisPtr` prefix path.
    pub fn read_into(&self, buf: &mut [u8]) -> u32 {
        let mut next = self.next.lock().unwrap();
        for b in buf.iter_mut() {
            *b = *next;
            *next = next.wrapping_add(1);
        }
        buf.len() as u32
    }
}

/// Mirrors `remote_trait::Greeter`; UniFFI generates the scaffolding but not the trait.
#[uniffi::export(remote)]
pub trait Greeter: Send + Sync {
    fn greet(&self, name: String) -> String;
}

struct PoliteGreeter;

impl Greeter for PoliteGreeter {
    fn greet(&self, name: String) -> String {
        format!("Good day, {name}")
    }
}

#[uniffi::export]
pub fn polite_greeter() -> Arc<dyn Greeter> {
    Arc::new(PoliteGreeter)
}

#[uniffi::export]
pub fn greet_with(greeter: Arc<dyn Greeter>, name: String) -> String {
    greeter.greet(name)
}

uniffi::setup_scaffolding!();
