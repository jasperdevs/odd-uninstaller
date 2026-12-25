//! `odduninstaller` on Windows. A terminal does not wait for a program with windows, so this one, which belongs to the
//! terminal, starts the app with `cli` in front, waits for it, and ends with its code. On Mac and Linux a script does it.

use std::path::PathBuf;
use std::process::{Command, ExitCode};

fn main() -> ExitCode {
    let Some(app) = app() else {
        eprintln!("OddUninstaller.exe is not there. Install OddUninstaller again.");
        return ExitCode::from(1);
    };
    leave_ctrl_c_to_the_app();
    match Command::new(&app).arg("cli").args(std::env::args_os().skip(1)).status() {
        Ok(status) => ExitCode::from(status.code().and_then(|code| u8::try_from(code).ok()).unwrap_or(1)),
        Err(error) => {
            eprintln!("OddUninstaller could not start. {error}");
            ExitCode::from(1)
        }
    }
}

/// The app is in the folder above this one.
fn app() -> Option<PathBuf> {
    let app = std::env::current_exe().ok()?.parent()?.parent()?.join("OddUninstaller.exe");
    app.is_file().then_some(app)
}

/// Ctrl+C reaches every program in the terminal. The app decides when it is safe to stop, and this one waits for that.
#[cfg(windows)]
fn leave_ctrl_c_to_the_app() {
    type Handler = unsafe extern "system" fn(u32) -> i32;
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn SetConsoleCtrlHandler(handler: Option<Handler>, add: i32) -> i32;
    }
    unsafe extern "system" fn stay(event: u32) -> i32 {
        i32::from(event <= 1) // Ctrl+C and Ctrl+Break, but not a terminal that closes
    }
    // SAFETY: the handler lives as long as the program, takes what Windows gives it and touches nothing else.
    unsafe { SetConsoleCtrlHandler(Some(stay), 1) };
}

#[cfg(not(windows))]
fn leave_ctrl_c_to_the_app() {}
