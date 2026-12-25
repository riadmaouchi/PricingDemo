use std::fmt;
use url::{Host, Url};

const DEVELOPMENT_EXPLORATION_PORT: u16 = 5175;
const DEVELOPMENT_HOSTS: [&str; 2] = ["localhost", "localtest.me"];

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct DeskHost {
    origin: Url,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum DeskHostRefusal {
    Unreadable,
    NotHttps,
    CarriesCredentials,
    CarriesAPath,
    IpAddress,
    DevelopmentHost,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Environment {
    Development,
    Production,
}

impl DeskHost {
    pub fn parse(address: &str, environment: Environment) -> Result<Self, DeskHostRefusal> {
        let url = Url::parse(address.trim()).map_err(|_| DeskHostRefusal::Unreadable)?;
        if url.scheme() != "https" {
            return Err(DeskHostRefusal::NotHttps);
        }

        if !url.username().is_empty() || url.password().is_some() {
            return Err(DeskHostRefusal::CarriesCredentials);
        }

        if url.path() != "/" || url.query().is_some() || url.fragment().is_some() {
            return Err(DeskHostRefusal::CarriesAPath);
        }

        match url.host() {
            Some(Host::Domain(domain)) if is_development(domain) && environment == Environment::Production => {
                Err(DeskHostRefusal::DevelopmentHost)
            }
            Some(Host::Domain(_)) => Ok(Self { origin: url }),
            Some(Host::Ipv4(_) | Host::Ipv6(_)) => Err(DeskHostRefusal::IpAddress),
            None => Err(DeskHostRefusal::Unreadable),
        }
    }

    #[must_use]
    pub fn origin(&self) -> &Url {
        &self.origin
    }

    #[must_use]
    pub fn frames(&self, url: &Url) -> bool {
        let mut exploration = self.origin.clone();
        let addressed = match self.origin.host_str() {
            Some("localhost") => exploration.set_port(Some(DEVELOPMENT_EXPLORATION_PORT)).is_ok(),
            Some(host) => exploration.set_host(Some(&format!("explore.{host}"))).is_ok(),
            None => false,
        };
        addressed && url.origin() == exploration.origin()
    }

    #[must_use]
    pub fn serves(&self, url: &Url) -> bool {
        url.origin() == self.origin.origin()
    }
}

impl fmt::Display for DeskHost {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(formatter, "{}", self.origin.origin().ascii_serialization())
    }
}

impl fmt::Display for DeskHostRefusal {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str(match self {
            Self::Unreadable => "is not a web address",
            Self::NotHttps => "must start with https",
            Self::CarriesCredentials => "carries a user or a password",
            Self::CarriesAPath => "goes beyond the host",
            Self::IpAddress => "is an IP address, not a name",
            Self::DevelopmentHost => "is one of a development machine",
        })
    }
}

fn is_development(domain: &str) -> bool {
    DEVELOPMENT_HOSTS
        .iter()
        .any(|development| domain == *development || domain.ends_with(&format!(".{development}")))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn an_https_origin_is_a_desk_host_whatever_its_port() {
        let host = DeskHost::parse(" https://desk.pricing.example:8443/ ", Environment::Production);

        assert_eq!(
            host.map(|host| host.to_string()),
            Ok("https://desk.pricing.example:8443".to_owned())
        );
        assert_eq!(
            DeskHost::parse("https://desk.pricing.example", Environment::Production).map(|host| host.to_string()),
            Ok("https://desk.pricing.example".to_owned())
        );
    }

    #[test]
    fn a_desk_host_is_refused_without_https_with_credentials_or_with_a_path() {
        let refusal = |address| DeskHost::parse(address, Environment::Production).err();

        assert_eq!(refusal("http://desk.pricing.example"), Some(DeskHostRefusal::NotHttps));
        assert_eq!(
            refusal("https://trader:secret@desk.pricing.example"),
            Some(DeskHostRefusal::CarriesCredentials)
        );
        assert_eq!(
            refusal("https://trader@desk.pricing.example"),
            Some(DeskHostRefusal::CarriesCredentials)
        );
        assert_eq!(refusal("https://desk.pricing.example/chain"), Some(DeskHostRefusal::CarriesAPath));
        assert_eq!(refusal("https://desk.pricing.example/?next=x"), Some(DeskHostRefusal::CarriesAPath));
        assert_eq!(refusal("https://desk.pricing.example/#top"), Some(DeskHostRefusal::CarriesAPath));
        assert_eq!(refusal("desk.pricing.example"), Some(DeskHostRefusal::Unreadable));
        assert_eq!(refusal("file:///etc/hosts"), Some(DeskHostRefusal::NotHttps));
    }

    #[test]
    fn an_ip_address_is_never_a_desk_host() {
        assert_eq!(
            DeskHost::parse("https://10.0.0.7", Environment::Development).err(),
            Some(DeskHostRefusal::IpAddress)
        );
        assert_eq!(
            DeskHost::parse("https://[::1]", Environment::Development).err(),
            Some(DeskHostRefusal::IpAddress)
        );
    }

    #[test]
    fn localhost_and_localtest_me_are_desk_hosts_in_development_only() {
        for address in [
            "https://localhost:5173",
            "https://pricing.localtest.me:8443",
            "https://localtest.me",
        ] {
            assert!(DeskHost::parse(address, Environment::Development).is_ok(), "{address}");
            assert_eq!(
                DeskHost::parse(address, Environment::Production).err(),
                Some(DeskHostRefusal::DevelopmentHost),
                "{address}"
            );
        }

        assert!(DeskHost::parse("https://notlocaltest.me", Environment::Production).is_ok());
    }

    #[test]
    fn a_desk_host_frames_its_exploration_page_only() {
        let host = |address| DeskHost::parse(address, Environment::Development).unwrap_or_else(|_| panic!("{address} should be accepted"));
        let url = |address: &str| Url::parse(address).unwrap_or_else(|_| panic!("{address} should parse"));

        assert!(host("https://desk.pricing.example:8443").frames(&url("https://explore.desk.pricing.example:8443/")));
        assert!(host("https://localhost:5173").frames(&url("https://localhost:5175/")));
        for address in [
            "https://explore.desk.pricing.example/",
            "http://explore.desk.pricing.example:8443/",
            "https://desk.pricing.example:8443/",
            "https://explore.evil.example:8443/",
        ] {
            assert!(!host("https://desk.pricing.example:8443").frames(&url(address)), "{address}");
        }
    }

    #[test]
    fn a_desk_host_serves_its_own_origin_only() {
        let Ok(host) = DeskHost::parse("https://desk.pricing.example", Environment::Production) else {
            panic!("the desk host should be accepted");
        };
        let url = |address: &str| Url::parse(address).unwrap_or_else(|_| panic!("{address} should parse"));

        assert!(host.serves(&url("https://desk.pricing.example/chain/BTC")));
        assert!(!host.serves(&url("https://desk.pricing.example:8443/")));
        assert!(!host.serves(&url("http://desk.pricing.example/")));
        assert!(!host.serves(&url("https://evil.example/")));
        assert_eq!(host.origin().as_str(), "https://desk.pricing.example/");
    }
}
