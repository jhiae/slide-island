#![windows_subsystem = "windows"]

// SlideIsland portable launcher: starts the bundled .NET runtime + managed app
// without requiring a system-wide .NET installation. It forwards every argument.

use std::env;
use std::fs::OpenOptions;
use std::io::Write;
use std::os::windows::process::CommandExt;
use std::path::{Path, PathBuf};
use std::process::Command;

const CREATE_NO_WINDOW: u32 = 0x0800_0000;

fn write_error(root: &Path, message: &str) {
    let log_path = root.join("SlideIsland-launcher.log");
    if let Ok(mut file) = OpenOptions::new().create(true).append(true).open(log_path) {
        let _ = writeln!(file, "{}", message);
    }
}

fn strip_verbatim_prefix(path: PathBuf) -> PathBuf {
    // canonicalize() can return \\?\C:\...; environment variables and the
    // Run-key launch command are cleaner without the verbatim prefix.
    let text = path.to_string_lossy();
    if let Some(rest) = text.strip_prefix(r"\\?\") {
        if rest.as_bytes().get(1) == Some(&b':') {
            return PathBuf::from(rest);
        }
    }
    path
}

fn main() {
    let launcher = strip_verbatim_prefix(
        env::current_exe().unwrap_or_else(|_| PathBuf::from("SlideIsland.exe")),
    );
    let root = launcher
        .parent()
        .map(Path::to_path_buf)
        .unwrap_or_else(|| PathBuf::from("."));
    let runtime_root = root.join("runtime");
    let dotnet = runtime_root.join("dotnet.exe");
    let app_dir = root.join("app");
    let app_dll = app_dir.join("SlideIsland.dll");
    let icon = app_dir.join("app.ico");

    if !dotnet.is_file() || !app_dll.is_file() {
        write_error(
            &root,
            &format!(
                "Missing bundled files: dotnet={} app={}",
                dotnet.display(),
                app_dll.display()
            ),
        );
        std::process::exit(2);
    }

    let mut command = Command::new(&dotnet);
    command
        .arg(&app_dll)
        .args(env::args_os().skip(1))
        .current_dir(&root)
        .env("DOTNET_ROOT", &runtime_root)
        .env("DOTNET_MULTILEVEL_LOOKUP", "0")
        .env("SLIDEISLAND_LAUNCHER_PATH", &launcher)
        .env("SLIDEISLAND_PORTABLE_ROOT", &root)
        .env("SLIDEISLAND_ICON_PATH", &icon);

    #[cfg(windows)]
    command.creation_flags(CREATE_NO_WINDOW);

    match command.status() {
        Ok(status) => std::process::exit(status.code().unwrap_or(1)),
        Err(error) => {
            write_error(&root, &format!("Could not start the bundled runtime: {error}"));
            std::process::exit(3);
        }
    }
}
