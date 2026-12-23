use crate::desk_host::{DeskHost, DeskHostRefusal, Environment};

pub const DESK_HOST_VARIABLE: &str = "PRICING_DESK_HOST";
pub const SIGN_IN_HOST_VARIABLE: &str = "PRICING_SIGN_IN_HOST";
pub const DEVELOPMENT_DESK_HOST: &str = "https://pricing.localtest.me:8443";
pub const DEVELOPMENT_SIGN_IN_HOST: &str = "https://identity.pricing.localtest.me:8443";

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ShellSettings {
    pub desk_host: DeskHost,
    pub sign_in_hosts: Vec<DeskHost>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum SettingsRefusal {
    NoDeskHost,
    DeskHost(DeskHostRefusal),
    SignInHost(DeskHostRefusal),
}

impl ShellSettings {
    pub fn read(lookup: impl Fn(&str) -> Option<String>, environment: Environment) -> Result<Self, SettingsRefusal> {
        let configured = lookup(DESK_HOST_VARIABLE).filter(|value| !value.trim().is_empty());
        let address = match (configured, environment) {
            (Some(address), _) => address,
            (None, Environment::Development) => DEVELOPMENT_DESK_HOST.to_owned(),
            (None, Environment::Production) => return Err(SettingsRefusal::NoDeskHost),
        };
        let desk_host = DeskHost::parse(&address, environment).map_err(SettingsRefusal::DeskHost)?;
        let sign_in_address = match (lookup(SIGN_IN_HOST_VARIABLE).filter(|value| !value.trim().is_empty()), environment) {
            (Some(address), _) => Some(address),
            (None, Environment::Development) => Some(DEVELOPMENT_SIGN_IN_HOST.to_owned()),
            (None, Environment::Production) => None,
        };
        let sign_in_hosts = sign_in_address
            .map(|value| DeskHost::parse(&value, environment).map_err(SettingsRefusal::SignInHost))
            .transpose()?
            .into_iter()
            .collect();
        Ok(Self { desk_host, sign_in_hosts })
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
            ShellSettings::read(lookup(&[]), Environment::Production),
            Err(SettingsRefusal::NoDeskHost)
        );
        assert_eq!(
            ShellSettings::read(lookup(&[(DESK_HOST_VARIABLE, "  ")]), Environment::Production),
            Err(SettingsRefusal::NoDeskHost)
        );
        let development = ShellSettings::read(lookup(&[(SIGN_IN_HOST_VARIABLE, "")]), Environment::Development);
        assert_eq!(
            development.map(|settings| (
                settings.desk_host.to_string(),
                settings.sign_in_hosts.iter().map(ToString::to_string).collect::<Vec<_>>()
            )),
            Ok((DEVELOPMENT_DESK_HOST.to_owned(), vec![DEVELOPMENT_SIGN_IN_HOST.to_owned()]))
        );
        let production = ShellSettings::read(
            lookup(&[(DESK_HOST_VARIABLE, "https://desk.pricing.example")]),
            Environment::Production,
        );
        assert_eq!(production.map(|settings| settings.sign_in_hosts.len()), Ok(0));
    }

    #[test]
    fn a_desk_or_sign_in_host_the_rules_refuse_stops_the_shell() {
        assert_eq!(
            ShellSettings::read(
                lookup(&[(DESK_HOST_VARIABLE, "http://desk.pricing.example")]),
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
                Environment::Production
            ),
            Err(SettingsRefusal::SignInHost(DeskHostRefusal::IpAddress))
        );
    }
}
