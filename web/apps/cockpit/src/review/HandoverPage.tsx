import { submitToGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { addCockpitViewMessages } from "../i18n/cockpitViewMessages";
import { HandoverNoteCard } from "./HandoverNoteCard";
import {
  draftOf,
  type HandoverNote,
  handoverNotesPath,
  handoverNotesQueryKey,
  longestHandoverText,
  saysSomething,
} from "./handover";
import { useHandoverNotes } from "./useHandoverNotes";
import { useProposedLines } from "./useProposedLines";
import "./HandoverPage.css";

addCockpitViewMessages();

const notesShown = 5;

const newNoteId = () => crypto.randomUUID();

function Writing() {
  const { t } = useTranslation();
  const textId = useId();
  const queries = useQueryClient();
  const { proposed, isIncomplete } = useProposedLines();
  const [id, setId] = useState(newNoteId);
  const [text, setText] = useState("");
  const [leftOut, setLeftOut] = useState<ReadonlySet<string>>(new Set());
  const draft = draftOf(id, text, proposed, leftOut);
  const writing = useMutation({
    mutationFn: () => submitToGateway<HandoverNote>(handoverNotesPath, draft),
    onSuccess: () => {
      setId(newNoteId());
      setText("");
      return queries.invalidateQueries({ queryKey: handoverNotesQueryKey });
    },
  });
  const choose = (key: string, isKept: boolean) =>
    setLeftOut((before) => new Set(isKept ? [...before].filter((other) => other !== key) : [...before, key]));
  return (
    <form
      className="handover-writing"
      onSubmit={(event) => {
        event.preventDefault();
        writing.mutate();
      }}
    >
      <label htmlFor={textId}>{t("handover.text")}</label>
      <Textarea
        id={textId}
        value={text}
        maxLength={longestHandoverText}
        placeholder={t("handover.placeholder")}
        onChange={(event) => setText(event.target.value)}
      />
      <fieldset className="handover-lines">
        <legend>{t("handover.joined")}</legend>
        {isIncomplete && <p role="alert">{t("handover.incomplete")}</p>}
        {proposed.length === 0 && !isIncomplete && <p className="panel-hint">{t("handover.nothingToJoin")}</p>}
        {proposed.map((line) => (
          <label key={line.key}>
            <input
              type="checkbox"
              checked={!leftOut.has(line.key)}
              onChange={(event) => choose(line.key, event.target.checked)}
            />
            <span>
              <span className="handover-note-kind">{t(`handover.kinds.${line.kind}`)}</span> {line.subject}
              <span className="handover-note-detail"> {line.detail}</span>
            </span>
          </label>
        ))}
      </fieldset>
      <div className="handover-send">
        <Button type="submit" disabled={writing.isPending || !saysSomething(draft)}>
          {t("handover.leave")}
        </Button>
        {writing.isError && <p role="alert">{t("handover.notKept")}</p>}
        {writing.isSuccess && text === "" && <p role="status">{t("handover.kept")}</p>}
      </div>
    </form>
  );
}

export function HandoverPage() {
  const { t } = useTranslation();
  const { data: notes, isError } = useHandoverNotes();
  return (
    <section className="handover" aria-label={t("handover.title")}>
      <Writing />
      <section className="handover-latest" aria-label={t("handover.latest")}>
        <h3 className="panel-title">{t("handover.latest")}</h3>
        {isError && <p role="alert">{t("handover.unavailable")}</p>}
        {notes?.length === 0 && <p className="panel-hint">{t("handover.none")}</p>}
        {(notes ?? []).slice(0, notesShown).map((note) => (
          <HandoverNoteCard key={note.id} note={note} />
        ))}
      </section>
    </section>
  );
}
