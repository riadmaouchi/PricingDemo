use serde::{Deserialize, Serialize};

pub const OPEN_PANELS_FILE: &str = "open-panels.json";
pub const MOST_OPEN_PANELS: usize = 12;

const PANEL_ADDRESS: &str = "/panel/";
const LONGEST_TITLE: usize = 120;

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct Panel {
    path: String,
    title: String,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PanelRefusal {
    NotAPanelAddress,
    TooManyPanels,
}

impl std::fmt::Display for PanelRefusal {
    fn fmt(&self, formatter: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        formatter.write_str(match self {
            PanelRefusal::NotAPanelAddress => "a window opens on a view of the desk only",
            PanelRefusal::TooManyPanels => "too many windows are open already",
        })
    }
}

impl Panel {
    pub fn new(path: &str, title: &str) -> Result<Self, PanelRefusal> {
        let view = path.strip_prefix(PANEL_ADDRESS).ok_or(PanelRefusal::NotAPanelAddress)?;
        let names_a_view = view.split('/').all(|segment| {
            !segment.is_empty()
                && segment
                    .chars()
                    .all(|letter| letter.is_ascii_alphanumeric() || letter == '-' || letter == '_')
        });
        if !names_a_view {
            return Err(PanelRefusal::NotAPanelAddress);
        }
        Ok(Self {
            path: path.to_owned(),
            title: title.chars().filter(|letter| !letter.is_control()).take(LONGEST_TITLE).collect(),
        })
    }

    #[must_use]
    pub fn path(&self) -> &str {
        &self.path
    }

    #[must_use]
    pub fn title(&self) -> &str {
        &self.title
    }

    #[must_use]
    pub fn window_label(&self) -> String {
        self.path.trim_start_matches('/').replace('/', ":")
    }
}

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct OpenPanels(Vec<Panel>);

impl OpenPanels {
    #[must_use]
    pub fn remembered(written: Option<&str>) -> Self {
        let read: Vec<Panel> = written.and_then(|content| serde_json::from_str(content).ok()).unwrap_or_default();
        let mut panels = Self::default();
        for panel in read {
            if let Ok(panel) = Panel::new(&panel.path, &panel.title) {
                let _ = panels.open(panel);
            }
        }
        panels
    }

    pub fn open(&mut self, panel: Panel) -> Result<(), PanelRefusal> {
        if let Some(known) = self.0.iter_mut().find(|known| known.path == panel.path) {
            *known = panel;
            return Ok(());
        }
        if self.0.len() == MOST_OPEN_PANELS {
            return Err(PanelRefusal::TooManyPanels);
        }
        self.0.push(panel);
        Ok(())
    }

    pub fn close(&mut self, window_label: &str) {
        self.0.retain(|panel| panel.window_label() != window_label);
    }

    pub fn iter(&self) -> impl Iterator<Item = &Panel> {
        self.0.iter()
    }

    #[must_use]
    pub fn written(&self) -> String {
        serde_json::json!(self.0).to_string()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn titled(path: &str, title: &str) -> Panel {
        Panel {
            path: path.to_owned(),
            title: title.to_owned(),
        }
    }

    fn panel(path: &str) -> Panel {
        titled(path, "Positions")
    }

    fn paths(panels: &OpenPanels) -> Vec<&str> {
        panels.iter().map(Panel::path).collect()
    }

    #[test]
    fn a_window_opens_on_a_view_of_the_desk_only() {
        assert_eq!(Panel::new("/panel/positions", "Positions"), Ok(panel("/panel/positions")));
        for refused in [
            "/positions",
            "/panel",
            "/panel/",
            "/panel//positions",
            "/panel/../bff/logout",
            "/panel/positions?next=1",
            "/panel/a%2Fb",
            "https://elsewhere.test/panel/positions",
            "//elsewhere.test/panel/positions",
            "",
        ] {
            assert_eq!(Panel::new(refused, ""), Err(PanelRefusal::NotAPanelAddress), "{refused}");
        }
    }

    #[test]
    fn each_view_and_each_chain_has_a_window_of_its_own() {
        assert_eq!(panel("/panel/positions").window_label(), "panel:positions");
        assert_eq!(panel("/panel/chain/BTC/2027-03-26").window_label(), "panel:chain:BTC:2027-03-26");
        assert_ne!(
            panel("/panel/chain/BTC-USD").window_label(),
            panel("/panel/chain/BTC/USD").window_label()
        );
    }

    #[test]
    fn a_title_is_shown_on_one_line_and_never_grows_without_end() {
        assert_eq!(Panel::new("/panel/news", "Market\nnews"), Ok(titled("/panel/news", "Marketnews")));
        assert_eq!(
            Panel::new("/panel/news", &"é".repeat(500)),
            Ok(titled("/panel/news", &"é".repeat(LONGEST_TITLE)))
        );
    }

    #[test]
    fn the_windows_left_open_come_back_and_a_closed_one_does_not() {
        let mut panels = OpenPanels::default();
        assert_eq!(panels.open(panel("/panel/positions")), Ok(()));
        assert_eq!(panels.open(panel("/panel/requests")), Ok(()));
        assert_eq!(panels.open(titled("/panel/positions", "My positions")), Ok(()));
        assert_eq!(paths(&panels), ["/panel/positions", "/panel/requests"]);
        assert_eq!(panels.iter().next().map(Panel::title), Some("My positions"));

        panels.close("panel:requests");
        panels.close("panel:never-opened");

        assert_eq!(OpenPanels::remembered(Some(&panels.written())), panels);
        assert_eq!(paths(&panels), ["/panel/positions"]);
    }

    #[test]
    fn a_remembered_file_is_checked_like_a_request_of_the_page() {
        let written = r#"[{"path":"/panel/news","title":"News"},{"path":"https://elsewhere.test/","title":"Other"}]"#;
        assert_eq!(paths(&OpenPanels::remembered(Some(written))), ["/panel/news"]);
        assert_eq!(OpenPanels::remembered(Some("not json")), OpenPanels::default());
        assert_eq!(OpenPanels::remembered(None), OpenPanels::default());
    }

    #[test]
    fn a_page_cannot_cover_the_screens_with_windows() {
        let mut panels = OpenPanels::default();
        for number in 0..MOST_OPEN_PANELS {
            assert_eq!(panels.open(panel(&format!("/panel/chain/U{number}"))), Ok(()));
        }
        assert_eq!(panels.open(panel("/panel/news")), Err(PanelRefusal::TooManyPanels));
        assert_eq!(panels.open(panel("/panel/chain/U0")), Ok(()));
        assert_eq!(panels.iter().count(), MOST_OPEN_PANELS);
    }

    #[test]
    fn a_refusal_says_why() {
        assert_eq!(
            PanelRefusal::NotAPanelAddress.to_string(),
            "a window opens on a view of the desk only"
        );
        assert_eq!(PanelRefusal::TooManyPanels.to_string(), "too many windows are open already");
    }
}
