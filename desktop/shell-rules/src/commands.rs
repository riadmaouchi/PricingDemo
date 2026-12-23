#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ShellCommand {
    Notify,
    OpenPanelWindow,
    KeepOnTop,
}

impl ShellCommand {
    pub const NAMES: [&'static str; 3] = ["notify", "open_panel_window", "keep_on_top"];

    pub const ALL: [ShellCommand; 3] = [ShellCommand::Notify, ShellCommand::OpenPanelWindow, ShellCommand::KeepOnTop];

    #[must_use]
    pub fn name(self) -> &'static str {
        match self {
            ShellCommand::Notify => "notify",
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

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Notification {
    title: String,
    body: String,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum NotificationRefusal {
    Empty,
    TooLong,
}

impl Notification {
    pub const LONGEST_TITLE: usize = 80;
    pub const LONGEST_BODY: usize = 280;

    pub fn new(title: &str, body: &str) -> Result<Self, NotificationRefusal> {
        let title = title.trim();
        let body = body.trim();
        if title.is_empty() {
            return Err(NotificationRefusal::Empty);
        }

        if title.chars().count() > Self::LONGEST_TITLE || body.chars().count() > Self::LONGEST_BODY {
            return Err(NotificationRefusal::TooLong);
        }

        Ok(Self {
            title: title.to_owned(),
            body: body.to_owned(),
        })
    }

    #[must_use]
    pub fn title(&self) -> &str {
        &self.title
    }

    #[must_use]
    pub fn body(&self) -> &str {
        &self.body
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_page_reaches_the_listed_commands_by_name_and_no_other() {
        assert_eq!(ShellCommand::named("notify"), Some(ShellCommand::Notify));
        assert_eq!(ShellCommand::named("open_panel_window"), Some(ShellCommand::OpenPanelWindow));
        assert_eq!(ShellCommand::named("keep_on_top"), Some(ShellCommand::KeepOnTop));
        assert_eq!(ShellCommand::named("run_process"), None);
        assert_eq!(ShellCommand::named("Notify"), None);
        assert_eq!(ShellCommand::named(""), None);
        let names: Vec<_> = ShellCommand::ALL.iter().map(|command| command.name()).collect();
        assert_eq!(names, ["notify", "open_panel_window", "keep_on_top"]);
        assert_eq!(names, ShellCommand::NAMES);
        let permissions: Vec<_> = ShellCommand::ALL.iter().map(|command| command.permission()).collect();
        assert_eq!(permissions, ["allow-notify", "allow-open-panel-window", "allow-keep-on-top"]);
    }

    #[test]
    fn a_notification_has_a_title_and_short_texts() {
        let notification = Notification::new("  Desk halted ", " Venue outage ");

        assert_eq!(notification.as_ref().map(Notification::title), Ok("Desk halted"));
        assert_eq!(notification.as_ref().map(Notification::body), Ok("Venue outage"));
        assert_eq!(
            Notification::new("Request", "").map(|notification| notification.body().to_owned()),
            Ok(String::new())
        );
        assert_eq!(Notification::new("   ", "body"), Err(NotificationRefusal::Empty));
        assert_eq!(
            Notification::new(&"t".repeat(Notification::LONGEST_TITLE + 1), ""),
            Err(NotificationRefusal::TooLong)
        );
        assert_eq!(
            Notification::new("title", &"b".repeat(Notification::LONGEST_BODY + 1)),
            Err(NotificationRefusal::TooLong)
        );
        assert!(Notification::new(&"é".repeat(Notification::LONGEST_TITLE), &"b".repeat(Notification::LONGEST_BODY)).is_ok());
    }
}
