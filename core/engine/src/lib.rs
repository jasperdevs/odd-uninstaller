//! The slow work of OddUninstaller. What is here was faster than in C#, see docs-internal/SPEED.md.
#![forbid(unsafe_code)]

use odd_border::{Answer, Ask, Call, Result, Trouble, engine};
use odd_walk::{Kind, Options};
use std::path::PathBuf;
use std::sync::atomic::{AtomicU64, Ordering};

engine! { size }

/// How many bytes the files in this folder have. Links are not followed, and what can't be read is left out.
fn size(ask: &mut Ask, call: &Call) -> Result<Answer> {
    Ok(Answer::new().number(measure(ask.path()?, call)? as i64))
}

fn measure(folder: PathBuf, call: &Call) -> Result<u64> {
    let total = AtomicU64::new(0);
    odd_walk::walk(vec![folder], &Options::default(), |folder| {
        call.check()?;
        let files = folder.entries.iter().filter(|entry| entry.kind == Kind::File);
        total.fetch_add(files.map(|file| file.size).sum(), Ordering::Relaxed);
        Ok::<_, Trouble>(())
    })?;
    Ok(total.into_inner())
}

#[cfg(test)]
mod tests {
    use super::*;
    use odd_border::Signal;
    use std::fs;

    #[test]
    fn adds_up_every_file_and_no_link() {
        let root = std::env::temp_dir().join(format!("odd-size-{}", std::process::id()));
        fs::create_dir_all(root.join("a/b")).unwrap();
        fs::write(root.join("one"), [0; 10]).unwrap();
        fs::write(root.join("a/b/two"), [0; 32]).unwrap();
        #[cfg(unix)]
        std::os::unix::fs::symlink(&root, root.join("a/round")).unwrap();
        let signal = Signal::default();
        let question = Answer::new().path(&root).into_bytes();
        let answer = size(&mut Ask::new(&question), &Call::new(&signal, |_| true)).unwrap();
        fs::remove_dir_all(&root).unwrap();
        assert_eq!(Ask::new(&answer.into_bytes()).number().unwrap(), 42);
        // A folder that is gone has nothing in it.
        let answer = size(&mut Ask::new(&question), &Call::new(&signal, |_| true)).unwrap();
        assert_eq!(Ask::new(&answer.into_bytes()).number().unwrap(), 0);
    }
}
