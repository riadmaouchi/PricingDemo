use crate::desk_host::{DeskHost, DeskHostRefusal, Environment};
use crate::shortcut::{ShortcutTakesAPlainKey, ShowDeskShortcut};
use serde::Deserialize;
use std::fmt;

pub const SETTINGS_FILE: &str = "settings.json";
pub const DESK_HOST_VARIABLE: &str = "PRICING_DESK_HOST";
pub const SIGN_IN_HOST_VARIABLE: &str = "PRICING_SIGN_IN_HOST";
pub const DEVELOPMENT_DESK_HOST: &str = "https://pricing.localtest.me:8443";
pub const DEVELOPMENT_SIGN_IN_HOST: &str = "https://identity.pricing.localtest.me:8443";

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ShellSettings {
    pub desk_host: DeskHost,
    pub sign_in_hosts: Vec<DeskHost>,
    pub show_desk_shortcut: Option<ShowDeskShortcut>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum SettingsRefusal {
    NoDeskHost,
    UnreadableFile,
    DeskHost(DeskHostRefusal),
    SignInHost(DeskHostRefusal),
    Shortcut(ShortcutTakesAPlainKey),
}

#[derive(Debug, Default, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct WrittenSettings {
    desk_host: Option<String>,
    sign_in_host: Option<String>,
    show_desk_shortcut: Option<String>,
}

impl ShellSettings {
    pub fn read(
        lookup: impl Fn(&str) -> Option<String>,
        settings_file: Option<&str>,
        environment: Environment,
    ) -> Result<Self, SettingsRefusal> {
        let written: WrittenSettings = settings_file
            .map(|content| serde_json::from_str(content).map_err(|_| SettingsRefusal::UnreadableFile))
            .transpose()?
            .unwrap_or_default();
        let show_desk_shortcut = ShowDeskShortcut::chosen(written.show_desk_shortcut.as_deref()).map_err(SettingsRefusal::Shortcut)?;
        let configured = |variable, in_the_file: Option<String>, in_development: &str| {
            stated(lookup(variable))
                .or_else(|| stated(in_the_file))
                .or_else(|| match environment {
                    Environment::Development => Some(in_development.to_owned()),
                    Environment::Production => None,
                })
        };
        let desk_address = configured(DESK_HOST_VARIABLE, written.desk_host, DEVELOPMENT_DESK_HOST).ok_or(SettingsRefusal::NoDeskHost)?;
        let desk_host = DeskHost::parse(&desk_address, environment).map_err(SettingsRefusal::DeskHost)?;
        let sign_in_hosts = configured(SIGN_IN_HOST_VARIABLE, written.sign_in_host, DEVELOPMENT_SIGN_IN_HOST)
            .map(|address| DeskHost::parse(&address, environment).map_err(SettingsRefusal::SignInHost))
            .transpose()?
            .into_iter()
            .collect();
        Ok(Self {
            desk_host,
            sign_in_hosts,
            show_desk_shortcut,
        })
    }
}

fn stated(address: Option<String>) -> Option<String> {
    address.filter(|value| !value.trim().is_empty())
}

impl fmt::Display for SettingsRefusal {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::NoDeskHost => write!(formatter, "no desk address is set"),
            Self::UnreadableFile => write!(formatter, "{SETTINGS_FILE} cannot be read"),
            Self::DeskHost(refusal) => write!(formatter, "the desk address {refusal}"),
            Self::SignInHost(refusal) => write!(formatter, "the sign-in address {refusal}"),
            Self::Shortcut(refusal) => write!(formatter, "the shortcut that shows the desk {refusal}"),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn lookup<'a>(values: &'a [(&'a str, &'a str)]) -> impl Fn(&str) -> Option<String> + 'a {
        move |name| values.iter().find(|(key, _)| *key == name).map(|(_, value)| (*value).to_owned())
    }

    #[test]
    fn the_shell_reads_its_desk_and_sign_in_hosts_from_the_environment() {
        let settings = ShellSettings::read(
            lookup(&[
                (DESK_HOST_VARIABLE, "https://desk.pricing.example"),
                (SIGN_IN_HOST_VARIABLE, "https://identity.pricing.example"),
            ]),
            None,
            Environment::Production,
        );

        let Ok(settings) = settings else {
            panic!("the settings should be read");
        };
        assert_eq!(settings.desk_host.to_string(), "https://desk.pricing.example");
        assert_eq!(
            settings.sign_in_hosts.iter().map(ToString::to_string).collect::<Vec<_>>(),
            ["https://identity.pricing.example"]
        );
    }

    #[test]
    fn without_a_desk_host_production_refuses_to_start_and_development_opens_the_workstation_desk() {
        assert_eq!(
            ShellSettings::read(lookup(&[]), None, Environment::Production),
            Err(SettingsRefusal::NoDeskHost)
        );
        assert_eq!(
            ShellSettings::read(lookup(&[(DESK_HOST_VARIABLE, "  ")]), None, Environment::Production),
            Err(SettingsRefusal::NoDeskHost)
        );
        let development = ShellSettings::read(lookup(&[(SIGN_IN_HOST_VARIABLE, "")]), None, Environment::Development);
        assert_eq!(
            development.map(|settings| (
                settings.desk_host.to_string(),
                settings.sign_in_hosts.iter().map(ToString::to_string).collect::<Vec<_>>()
            )),
            Ok((DEVELOPMENT_DESK_HOST.to_owned(), vec![DEVELOPMENT_SIGN_IN_HOST.to_owned()]))
        );
        let production = ShellSettings::read(
            lookup(&[(DESK_HOST_VARIABLE, "https://desk.pricing.example")]),
            None,
            Environment::Production,
        );
        assert_eq!(production.map(|settings| settings.sign_in_hosts.len()), Ok(0));
    }

    #[test]
    fn a_desk_or_sign_in_host_the_rules_refuse_stops_the_shell() {
        assert_eq!(
            ShellSettings::read(
                lookup(&[(DESK_HOST_VARIABLE, "http://desk.pricing.example")]),
                None,
                Environment::Production
            ),
            Err(SettingsRefusal::DeskHost(DeskHostRefusal::NotHttps))
        );
        assert_eq!(
            ShellSettings::read(
                lookup(&[
                    (DESK_HOST_VARIABLE, "https://desk.pricing.example"),
                    (SIGN_IN_HOST_VARIABLE, "https://10.0.0.1")
                ]),
                None,
                Environment::Production
            ),
            Err(SettingsRefusal::SignInHost(DeskHostRefusal::IpAddress))
        );
    }
    const FILE: &str = r#"{ "deskHost": "https://desk.pricing.example", "signInHost": "https://identity.pricing.example" }"#;

    fn hosts(settings: Result<ShellSettings, SettingsRefusal>) -> Result<(String, Vec<String>), SettingsRefusal> {
        settings.map(|settings| {
            (
                settings.desk_host.to_string(),
                settings.sign_in_hosts.iter().map(ToString::to_string).collect(),
            )
        })
    }

    #[test]
    fn an_installed_shell_reads_its_hosts_from_the_settings_file() {
        assert_eq!(
            hosts(ShellSettings::read(lookup(&[]), Some(FILE), Environment::Production)),
            Ok((
                "https://desk.pricing.example".to_owned(),
                vec!["https://identity.pricing.example".to_owned()]
            ))
        );
        assert_eq!(
            hosts(ShellSettings::read(
                lookup(&[]),
                Some(r#"{ "deskHost": "https://desk.pricing.example" }"#),
                Environment::Production
            )),
            Ok(("https://desk.pricing.example".to_owned(), vec![]))
        );
    }

    #[test]
    fn the_environment_wins_over_the_settings_file() {
        assert_eq!(
            hosts(ShellSettings::read(
                lookup(&[(DESK_HOST_VARIABLE, "https://staging.pricing.example")]),
                Some(FILE),
                Environment::Production
            )),
            Ok((
                "https://staging.pricing.example".to_owned(),
                vec!["https://identity.pricing.example".to_owned()]
            ))
        );
    }

    #[test]
    fn a_settings_file_that_says_anything_else_is_refused() {
        for content in [
            "",
            "not json",
            "[]",
            r#"{ "deskhost": "https://desk.pricing.example" }"#,
            r#"{ "deskHost": 7 }"#,
        ] {
            assert_eq!(
                ShellSettings::read(lookup(&[]), Some(content), Environment::Production),
                Err(SettingsRefusal::UnreadableFile),
                "{content}"
            );
        }
        assert_eq!(
            ShellSettings::read(lookup(&[]), Some("{}"), Environment::Production),
            Err(SettingsRefusal::NoDeskHost)
        );
        assert_eq!(
            ShellSettings::read(
                lookup(&[]),
                Some(r#"{ "deskHost": "http://desk.pricing.example" }"#),
                Environment::Production
            ),
            Err(SettingsRefusal::DeskHost(DeskHostRefusal::NotHttps))
        );
    }

    #[test]
    fn the_shortcut_that_shows_the_desk_is_chosen_in_the_settings_file() {
        let shortcut_of = |line: &str| {
            let content = format!(r#"{{ "deskHost": "https://desk.pricing.example"{line} }}"#);
            ShellSettings::read(lookup(&[]), Some(&content), Environment::Production)
                .map(|settings| settings.show_desk_shortcut.map(|shortcut| shortcut.keys().to_owned()))
        };

        assert_eq!(shortcut_of(""), Ok(Some("CommandOrControl+Shift+D".to_owned())));
        assert_eq!(shortcut_of(r#", "showDeskShortcut": "Alt+F9""#), Ok(Some("Alt+F9".to_owned())));
        assert_eq!(shortcut_of(r#", "showDeskShortcut": """#), Ok(None));
        assert_eq!(
            shortcut_of(r#", "showDeskShortcut": "D""#),
            Err(SettingsRefusal::Shortcut(ShortcutTakesAPlainKey))
        );
    }

    #[test]
    fn a_refusal_tells_the_trader_what_to_correct() {
        let told = [
            (SettingsRefusal::NoDeskHost, "no desk address is set"),
            (SettingsRefusal::UnreadableFile, "settings.json cannot be read"),
            (
                SettingsRefusal::DeskHost(DeskHostRefusal::NotHttps),
                "the desk address must start with https",
            ),
            (
                SettingsRefusal::DeskHost(DeskHostRefusal::Unreadable),
                "the desk address is not a web address",
            ),
            (
                SettingsRefusal::DeskHost(DeskHostRefusal::CarriesCredentials),
                "the desk address carries a user or a password",
            ),
            (
                SettingsRefusal::SignInHost(DeskHostRefusal::CarriesAPath),
                "the sign-in address goes beyond the host",
            ),
            (
                SettingsRefusal::SignInHost(DeskHostRefusal::IpAddress),
                "the sign-in address is an IP address, not a name",
            ),
            (
                SettingsRefusal::DeskHost(DeskHostRefusal::DevelopmentHost),
                "the desk address is one of a development machine",
            ),
            (
                SettingsRefusal::Shortcut(ShortcutTakesAPlainKey),
                "the shortcut that shows the desk must hold Command, Control or Alt, or every application would lose that key",
            ),
        ];
        for (refusal, text) in told {
            assert_eq!(refusal.to_string(), text);
        }
    }
}
