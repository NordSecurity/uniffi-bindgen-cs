/* This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/. */

mod exclusions;
pub mod gen_cs;

use anyhow::{bail, Context, Result};
use camino::{Utf8Path, Utf8PathBuf};
use clap::Parser;
use fs_err as fs;
pub use gen_cs::generate_bindings;
use std::collections::{BTreeSet, HashMap, HashSet};
use uniffi_bindgen::interface::ComponentInterface;
use uniffi_bindgen::{
    BindgenLoader, BindgenPaths, BindgenPathsLayer, CargoMetadataOptions, Component, GlobalConfig,
};

#[derive(Parser)]
#[clap(name = "uniffi-bindgen")]
#[clap(version = clap::crate_version!())]
#[clap(propagate_version = true)]
struct Cli {
    /// Directory in which to write generated files. Default is same folder as .udl file.
    #[clap(long, short)]
    out_dir: Option<Utf8PathBuf>,

    /// Path to a config file: either a `uniffi.toml`-style table merged over every crate's own
    /// `uniffi.toml`, or a global config file with `[defaults]`, `[crates.<name>]` and
    /// `[crate-roots]` sections.
    #[clap(long, short)]
    config: Option<Utf8PathBuf>,

    /// Accepted for compatibility and ignored: a library source is recognised by its extension.
    #[clap(long = "library")]
    _library_mode: bool,

    /// Only generate bindings for this crate.
    #[clap(long = "crate")]
    crate_name: Option<String>,

    /// Source to generate bindings from: a UDL file, a library file, or `src:<crate-name>` to
    /// read the crate's Rust sources without building it.
    source: Utf8PathBuf,

    /// Do not try to format the generated bindings.
    #[clap(long, short)]
    no_format: bool,

    /// Run `cargo metadata` without dependencies. External types from crates outside the
    /// workspace are then not resolved.
    #[clap(long)]
    metadata_no_deps: bool,

    /// Features to enable when reading Rust sources.
    #[clap(long, short)]
    features: Vec<String>,

    /// Enable all features when reading Rust sources.
    #[clap(long)]
    all_features: bool,

    /// Do not enable default features when reading Rust sources.
    #[clap(long)]
    no_default_features: bool,

    /// Target triple to use when reading Rust sources. Defaults to the host.
    #[clap(long)]
    target: Option<String>,
}

pub fn main() -> Result<()> {
    generate(Cli::parse())
}

fn generate(cli: Cli) -> Result<()> {
    let source = cli.source.as_path();
    let is_udl = source
        .extension()
        .is_some_and(|ext| ext.eq_ignore_ascii_case("udl"));
    let is_src = source.as_str().starts_with("src:");

    let out_dir = match (cli.out_dir, is_udl) {
        (Some(out_dir), _) => out_dir,
        (None, true) => source
            .parent()
            .context("UDL file has no parent directory")?
            .to_owned(),
        (None, false) => bail!("--out-dir is required unless the source is a UDL file"),
    };

    let mut paths = BindgenPaths::default();
    let (global_config, config_override) = load_config(cli.config.as_deref(), &mut paths)?;
    if is_udl {
        // A UDL file belongs to the crate it sits in, so that crate's `uniffi.toml` is found
        // without `cargo metadata`, and generation works outside a Cargo workspace.
        let crate_root = uniffi_bindgen::guess_crate_root(source)?;
        paths.add_layer(UdlCrateRoot(crate_root.to_owned()));
    } else {
        paths.add_cargo_metadata_layer(CargoMetadataOptions {
            no_deps: cli.metadata_no_deps,
            all_features: cli.all_features,
            no_default_features: cli.no_default_features,
            features: cli.features,
        })?;
    }
    let loader = BindgenLoader::new(paths, global_config).with_target(cli.target);

    let metadata = loader.load_metadata(source)?;
    if let Some(crate_name) = &cli.crate_name {
        if !metadata.contains_key(crate_name) {
            bail!("Crate {crate_name} not found in {source}");
        }
    }
    // Only a shared library names the library the bindings load; a static library or a UDL
    // file leaves it to `cdylib_name`, or to the `uniffi_<namespace>` default.
    let cdylib = if is_src {
        loader.library_name(source)
    } else {
        uniffi_bindgen::calc_cdylib_name(source).map(str::to_owned)
    };

    let cis = loader.load_cis(source, metadata)?;
    let mut components = loader.load_components(cis, |ci, toml| {
        parse_config(ci, toml, config_override.as_ref(), cdylib.as_deref())
    })?;
    prepare_components(&mut components)?;
    for c in &mut components {
        // After exclusions and renames, which change what the FFI functions are called.
        c.ci.derive_ffi_funcs()
            .context("Failed to derive FFI functions")?;
    }

    fs::create_dir_all(&out_dir)?;
    for Component { ci, config } in &components {
        if cli
            .crate_name
            .as_ref()
            .is_some_and(|name| name != ci.crate_name())
        {
            continue;
        }
        write_bindings(ci, config, &out_dir, !cli.no_format)?;
    }
    Ok(())
}

/// Reads `--config`. A global config file goes to `uniffi_bindgen`, which merges it with each
/// crate's `uniffi.toml`; any other file is returned to be merged over every crate's config.
fn load_config(
    path: Option<&Utf8Path>,
    paths: &mut BindgenPaths,
) -> Result<(GlobalConfig, Option<toml::value::Table>)> {
    const GLOBAL_SECTIONS: [&str; 3] = ["defaults", "crates", "crate-roots"];

    let Some(path) = path else {
        return Ok((GlobalConfig::default(), None));
    };
    let contents = fs::read_to_string(path)?;
    let table: toml::value::Table =
        toml::from_str(&contents).with_context(|| format!("parse toml: {path}"))?;

    let is_global = |key: &String| GLOBAL_SECTIONS.contains(&key.as_str());
    if !table.keys().any(is_global) {
        return Ok((GlobalConfig::default(), Some(table)));
    }
    if let Some(key) = table.keys().find(|key| !is_global(key)) {
        bail!(
            "{path} mixes the sections of a global config file ({}) with `{key}`. Move `{key}` \
             under `[defaults]` or `[crates.<name>]`.",
            GLOBAL_SECTIONS.join(", ")
        );
    }
    let (config, crate_roots) = GlobalConfig::from_file(path)?;
    if let Some(crate_roots) = crate_roots {
        paths.add_layer(crate_roots);
    }
    Ok((config, None))
}

/// The crate a UDL file sits in, answering for the one crate a UDL source describes.
struct UdlCrateRoot(Utf8PathBuf);

impl BindgenPathsLayer for UdlCrateRoot {
    fn get_crate_root(&self, _crate_name: &str) -> Option<Utf8PathBuf> {
        Some(self.0.clone())
    }
}

fn parse_config(
    ci: &ComponentInterface,
    root_toml: toml::Value,
    config_override: Option<&toml::value::Table>,
    cdylib: Option<&str>,
) -> Result<gen_cs::Config> {
    let toml::Value::Table(mut root_toml) = root_toml else {
        bail!("the configuration of {} is not a table", ci.crate_name());
    };
    if let Some(config_override) = config_override {
        uniffi_bindgen::merge_toml(&mut root_toml, config_override.clone())?;
    }
    let mut config: gen_cs::Config = match root_toml.get("bindings").and_then(|b| b.get("csharp")) {
        Some(v) => v.clone().try_into()?,
        None => Default::default(),
    };
    config
        .namespace
        .get_or_insert_with(|| format!("uniffi.{}", ci.namespace()));
    config.cdylib_name.get_or_insert_with(|| {
        cdylib.map_or_else(|| format!("uniffi_{}", ci.namespace()), str::to_owned)
    });
    Ok(config)
}

/// Applies each component's `exclude` and `rename`, and points every component at the
/// namespaces of the others.
fn prepare_components(components: &mut [Component<gen_cs::Config>]) -> Result<()> {
    // A `--config` override applies to every component, so an `exclude` entry only has to
    // match in one of them.
    let mut unmatched = BTreeSet::new();
    let mut matched = HashSet::new();
    for c in &mut *components {
        // Exclusions are applied before renaming, so `exclude` names the original items.
        if !c.config.exclude().is_empty() {
            let missing = exclusions::apply_exclusions(&mut c.ci, c.config.exclude())?;
            for entry in c.config.exclude() {
                if missing.contains(&entry.as_str()) {
                    unmatched.insert(entry.clone());
                } else {
                    matched.insert(entry.clone());
                }
            }
        }

        if !c.config.rename().is_empty() {
            uniffi_bindgen::interface::rename(&mut c.ci, c.config.rename());
        }
    }
    let unmatched: Vec<_> = unmatched
        .iter()
        .filter(|e| !matched.contains(*e))
        .map(String::as_str)
        .collect();
    if !unmatched.is_empty() {
        let one = unmatched.len() == 1;
        bail!(
            "`exclude` {} nothing in any component, so {} silently not excluding anything. \
             Note that exclusions are applied before renaming, so they name the original \
             Rust items rather than the renamed ones. Offending {}: {}",
            if one {
                "entry matches"
            } else {
                "entries match"
            },
            if one { "it is" } else { "they are" },
            if one { "entry" } else { "entries" },
            unmatched.join(", ")
        );
    }

    let packages = HashMap::<String, String>::from_iter(
        components
            .iter()
            .map(|c| (c.ci.crate_name().to_string(), c.config.package_name())),
    );
    for c in &mut *components {
        for (ext_crate, ext_package) in &packages {
            if ext_crate != c.ci.crate_name() && !c.config.external_packages.contains_key(ext_crate)
            {
                c.config
                    .external_packages
                    .insert(ext_crate.to_string(), ext_package.clone());
            }
        }
    }
    Ok(())
}

fn write_bindings(
    ci: &ComponentInterface,
    config: &gen_cs::Config,
    out_dir: &Utf8Path,
    try_format_code: bool,
) -> Result<()> {
    let bindings_file = out_dir.join(format!("{}.cs", ci.namespace()));
    println!("Writing bindings file {bindings_file}");
    let bindings = gen_cs::formatting::add_header(generate_bindings(config, ci)?);
    fs::write(&bindings_file, bindings)?;

    if try_format_code {
        let _ = gen_cs::formatting::format(&bindings_file).map_err(|e| {
            println!(
                "Warning: Unable to auto-format {} using CSharpier (hint: 'dotnet tool install -g csharpier'): {e:?}",
                bindings_file.file_name().unwrap(),
            )
        });
    }
    Ok(())
}
