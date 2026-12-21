//! Avisa quando algo muda na pasta (ReadDirectoryChangesW no Windows, FSEvents no
//! macOS, inotify no Linux), agrupando rajadas de eventos.

use crate::index::META_DIR;
use anyhow::Result;
use notify::{Event, EventKind, RecommendedWatcher, RecursiveMode, Watcher};
use std::path::{Path, PathBuf};
use std::sync::mpsc;
use std::time::Duration;

/// Espera a pasta ficar quieta por esse tempo antes de avisar, para não
/// sincronizar um arquivo que ainda está sendo gravado.
const QUIET: Duration = Duration::from_millis(800);

fn only_meta(event: &Event, root: &Path) -> bool {
    event.paths.iter().all(|p| {
        p.strip_prefix(root)
            .map(|rel| rel.components().next().is_some_and(|c| c.as_os_str() == META_DIR))
            .unwrap_or(false)
    })
}

/// Começa a observar `root`. O retorno precisa continuar vivo enquanto observar.
pub fn spawn(root: PathBuf, on_change: impl Fn() + Send + 'static) -> Result<RecommendedWatcher> {
    let (tx, rx) = mpsc::channel::<()>();
    let base = root.clone();
    let mut watcher = notify::recommended_watcher(move |res: notify::Result<Event>| {
        if let Ok(event) = res
            && !matches!(event.kind, EventKind::Access(_))
            && !only_meta(&event, &base)
        {
            let _ = tx.send(());
        }
    })?;
    watcher.watch(&root, RecursiveMode::Recursive)?;
    std::thread::spawn(move || {
        while rx.recv().is_ok() {
            while rx.recv_timeout(QUIET).is_ok() {}
            on_change();
        }
    });
    Ok(watcher)
}
