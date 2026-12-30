import { useDeskFormatters } from "@pricing/desk-kit/i18n/deskLanguage";
import { useTranslation } from "react-i18next";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import type { HandoverNote } from "./handover";
import "./HandoverNoteCard.css";

addCockpitViewMessages();

export function HandoverNoteCard({ note }: Readonly<{ note: HandoverNote }>) {
  const { t } = useTranslation();
  const formatters = useDeskFormatters();
  const heading = t("handover.writtenBy", {
    trader: note.writtenBy,
    at: formatters.appointment.format(Date.parse(note.writtenAt)),
  });
  return (
    <article className="handover-note" aria-label={heading}>
      <p className="panel-hint">{heading}</p>
      {note.text !== "" && <p className="handover-note-text">{note.text}</p>}
      {note.lines.length > 0 && (
        <ul className="handover-note-lines">
          {note.lines.map((line) => (
            <li key={`${line.kind}|${line.subject}|${line.detail}`}>
              <span className="handover-note-kind">{t(`handover.kinds.${line.kind}`)}</span> {line.subject}
              <span className="handover-note-detail"> {line.detail}</span>
            </li>
          ))}
        </ul>
      )}
    </article>
  );
}
