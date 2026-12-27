use std::fmt;

const DEFAULT_SHORTCUT: &str = "CommandOrControl+Shift+D";
const HELD_KEYS: [&str; 10] = [
    "commandorcontrol",
    "cmdorctrl",
    "command",
    "cmd",
    "control",
    "ctrl",
    "alt",
    "option",
    "super",
    "meta",
];

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ShowDeskShortcut(String);

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ShortcutTakesAPlainKey;

impl ShowDeskShortcut {
    pub fn chosen(written: Option<&str>) -> Result<Option<Self>, ShortcutTakesAPlainKey> {
        let keys = written.unwrap_or(DEFAULT_SHORTCUT).trim();
        if keys.is_empty() {
            return Ok(None);
        }
        let holds_a_modifier = keys
            .rsplit_once('+')
            .is_some_and(|(held, _)| held.split('+').any(|key| HELD_KEYS.contains(&key.trim().to_lowercase().as_str())));
        if holds_a_modifier {
            Ok(Some(Self(keys.to_owned())))
        } else {
            Err(ShortcutTakesAPlainKey)
        }
    }

    #[must_use]
    pub fn keys(&self) -> &str {
        &self.0
    }
}

impl fmt::Display for ShortcutTakesAPlainKey {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(
            formatter,
            "must hold Command, Control or Alt, or every application would lose that key"
        )
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn keys_of(written: Option<&str>) -> Result<Option<String>, ShortcutTakesAPlainKey> {
        ShowDeskShortcut::chosen(written).map(|shortcut| shortcut.map(|chosen| chosen.keys().to_owned()))
    }

    #[test]
    fn the_desk_has_a_shortcut_unless_the_trader_chooses_another_or_none() {
        assert_eq!(keys_of(None), Ok(Some("CommandOrControl+Shift+D".to_owned())));
        assert_eq!(keys_of(Some(" Alt+F9 ")), Ok(Some("Alt+F9".to_owned())));
        assert_eq!(keys_of(Some("")), Ok(None));
        assert_eq!(keys_of(Some("  ")), Ok(None));
    }

    #[test]
    fn a_shortcut_that_would_take_a_key_from_every_application_is_refused() {
        for taken in ["D", "F9", "Shift+D", "Control", "+D", "D+Control"] {
            assert_eq!(keys_of(Some(taken)), Err(ShortcutTakesAPlainKey), "{taken}");
        }
        for held in HELD_KEYS {
            assert!(keys_of(Some(&format!("Shift + {} + D", held.to_uppercase()))).is_ok(), "{held}");
        }
    }
}
