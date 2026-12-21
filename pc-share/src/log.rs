//! Saída de mensagens do motor. A linha de comando imprime; o app manda para a
//! interface. Cada thread do motor registra para onde vão as mensagens dela.

use std::cell::RefCell;
use std::sync::Arc;

pub type Sink = Arc<dyn Fn(&str) + Send + Sync>;

thread_local! {
    static SINK: RefCell<Option<Sink>> = const { RefCell::new(None) };
}

pub fn set(sink: Sink) {
    SINK.with(|s| *s.borrow_mut() = Some(sink));
}

pub fn emit(text: &str) {
    SINK.with(|s| match &*s.borrow() {
        Some(sink) => sink(text),
        None => println!("{text}"),
    });
}

/// Como `println!`, mas vai para o destino registrado na thread.
#[macro_export]
macro_rules! say {
    ($($t:tt)*) => { $crate::log::emit(&format!($($t)*)) };
}
