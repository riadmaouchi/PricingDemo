use crate::desk_host::DeskHost;
use url::{Origin, Url};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Navigation {
    StaysInTheShell,
    OpensInTheSystemBrowser,
    Refused,
}

#[derive(Debug, Clone)]
pub struct NavigationRules {
    desk_host: DeskHost,
    sign_in_origins: Vec<Origin>,
}

impl NavigationRules {
    #[must_use]
    pub fn new(desk_host: DeskHost, sign_in_hosts: &[DeskHost]) -> Self {
        Self {
            desk_host,
            sign_in_origins: sign_in_hosts.iter().map(|host| host.origin().origin()).collect(),
        }
    }

    #[must_use]
    pub fn of(&self, target: &Url) -> Navigation {
        if self.desk_host.serves(target) || self.desk_host.frames(target) || self.sign_in_origins.contains(&target.origin()) {
            return Navigation::StaysInTheShell;
        }

        match target.scheme() {
            "https" | "http" | "mailto" => Navigation::OpensInTheSystemBrowser,
            _ => Navigation::Refused,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::desk_host::Environment;

    fn host(address: &str) -> DeskHost {
        DeskHost::parse(address, Environment::Production).unwrap_or_else(|refusal| panic!("{address} refused: {refusal:?}"))
    }

    fn url(address: &str) -> Url {
        Url::parse(address).unwrap_or_else(|_| panic!("{address} should parse"))
    }

    fn rules() -> NavigationRules {
        NavigationRules::new(host("https://desk.pricing.example"), &[host("https://identity.pricing.example")])
    }

    #[test]
    fn the_desk_and_its_sign_in_stay_in_the_shell() {
        assert_eq!(
            rules().of(&url("https://desk.pricing.example/positions")),
            Navigation::StaysInTheShell
        );
        assert_eq!(
            rules().of(&url("https://explore.desk.pricing.example/")),
            Navigation::StaysInTheShell
        );
        assert_eq!(
            rules().of(&url(
                "https://identity.pricing.example/realms/pricing/protocol/openid-connect/auth?client_id=desk"
            )),
            Navigation::StaysInTheShell
        );
    }

    #[test]
    fn any_other_web_page_opens_in_the_system_browser() {
        assert_eq!(
            rules().of(&url("https://docs.pricing.example/")),
            Navigation::OpensInTheSystemBrowser
        );
        assert_eq!(
            rules().of(&url("http://desk.pricing.example/")),
            Navigation::OpensInTheSystemBrowser
        );
        assert_eq!(
            rules().of(&url("https://desk.pricing.example:8443/")),
            Navigation::OpensInTheSystemBrowser
        );
        assert_eq!(rules().of(&url("mailto:desk@pricing.example")), Navigation::OpensInTheSystemBrowser);
    }

    #[test]
    fn local_files_scripts_and_data_are_refused() {
        for address in [
            "file:///etc/passwd",
            "javascript:alert(1)",
            "data:text/html,<b>x</b>",
            "ftp://desk.pricing.example/",
        ] {
            assert_eq!(rules().of(&url(address)), Navigation::Refused, "{address}");
        }
    }

    #[test]
    fn without_a_sign_in_host_only_the_desk_stays_in_the_shell() {
        let rules = NavigationRules::new(host("https://desk.pricing.example"), &[]);

        assert_eq!(
            rules.of(&url("https://identity.pricing.example/")),
            Navigation::OpensInTheSystemBrowser
        );
        assert_eq!(rules.of(&url("https://desk.pricing.example/")), Navigation::StaysInTheShell);
    }
}
