#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ShellCommand {
    OpenPanelWindow,
    KeepOnTop,
}

impl ShellCommand {
    pub const NAMES: [&'static str; 2] = ["open_panel_window", "keep_on_top"];

    pub const ALL: [ShellCommand; 2] = [ShellCommand::OpenPanelWindow, ShellCommand::KeepOnTop];

    #[must_use]
    pub fn name(self) -> &'static str {
        match self {
            ShellCommand::OpenPanelWindow => "open_panel_window",
            ShellCommand::KeepOnTop => "keep_on_top",
        }
    }

    #[must_use]
    pub fn permission(self) -> String {
        format!("allow-{}", self.name().replace('_', "-"))
    }

    #[must_use]
    pub fn named(name: &str) -> Option<ShellCommand> {
        Self::ALL.into_iter().find(|command| command.name() == name)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_page_reaches_the_listed_commands_by_name_and_no_other() {
        assert_eq!(ShellCommand::named("notify"), None);
        assert_eq!(ShellCommand::named("open_panel_window"), Some(ShellCommand::OpenPanelWindow));
        assert_eq!(ShellCommand::named("keep_on_top"), Some(ShellCommand::KeepOnTop));
        assert_eq!(ShellCommand::named("run_process"), None);
        assert_eq!(ShellCommand::named("Notify"), None);
        assert_eq!(ShellCommand::named(""), None);
        let names: Vec<_> = ShellCommand::ALL.iter().map(|command| command.name()).collect();
        assert_eq!(names, ["open_panel_window", "keep_on_top"]);
        assert_eq!(names, ShellCommand::NAMES);
        let permissions: Vec<_> = ShellCommand::ALL.iter().map(|command| command.permission()).collect();
        assert_eq!(permissions, ["allow-open-panel-window", "allow-keep-on-top"]);
    }
}
