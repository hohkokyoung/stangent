import { useState } from 'react';
import type { Feature, LinkedTicket } from './types';
import { NotInFsdAnswers, type PlaceSentence, type RuleOn, type SectionChoice } from './Place';
import { Dot, findingMark, rulingSentence, RulingTicket, type TicketActions } from './TruthMap';

export type Deciding = { sections: SectionChoice[]; onPlace: PlaceSentence; onRule: RuleOn };

/** D762: the one question on a feature the FSD has no section for. Its answer covers everything in it that has none of its own. */
export function FeatureQuestion({ feature, name, where, covers, deciding, tickets = [], actions }: {
  feature: Feature; name: string; /** Where the app has it, in words, or empty. */ where: string; /** How many things in it have no answer of their own. */ covers: number; deciding?: Deciding;
  tickets?: LinkedTicket[]; actions?: TicketActions;
}) {
  const [changing, setChanging] = useState(false);
  const q = feature.question;
  const on = `feature:${feature.id}`;
  const open = q.waiting || feature.leftOut || changing;
  const mark = feature.leftOut ? { word: 'Left out of the FSD', tone: 'neutral' } : q.waiting ? { word: 'Needs your ruling', tone: 'accent' } : findingMark(q);
  const s = rulingSentence(q);
  const answers = deciding && <NotInFsdAnswers on={on} name={name} sections={deciding.sections} onPlace={deciding.onPlace} big
    onRule={async (o, a) => { await deciding.onRule(o, a); setChanging(false); }} />;
  return (
    <div className="finding">
      <div className="finding-head">
        <Dot tone={mark.tone} word={mark.word} />
        <span className="finding-kind-says">The app has it; the FSD doesn't mention it.</span>
      </div>
      <p className="feature-question">
        The app has {name}{where ? ` (${where})` : ''}. The FSD says nothing about it. <strong>Should it?</strong>
      </p>
      <div className={q.waiting ? 'ruling-strip waiting' : 'ruling-strip'}>
        {feature.leftOut && <p className="answer-say">This project's settings already leave this screen out of the FSD, so nothing waits on you. You can still answer.</p>}
        {!q.waiting && !feature.leftOut && <span className="finding-ruling">{s.lead}<strong>{s.decision}</strong>{s.tail}</span>}
        {open && answers}
        {open && covers > 0 && <p className="answer-say">Your answer covers the {covers === 1 ? 'one thing' : `${covers} things`} in it listed below. You can answer any of them on its own.</p>}
        {!open && deciding && (
          q.committed === false
            ? <button type="button" className="link-button inline" onClick={() => deciding.onRule(on, 'clear')}>Undo this answer</button>
            : <button type="button" className="link-button inline" onClick={() => setChanging(true)}>Change</button>
        )}
        {changing && <button type="button" className="link-button inline" onClick={() => setChanging(false)}>Keep the ruling as it is</button>}
        {!open && <RulingTicket f={q} tickets={tickets} actions={actions} />}
      </div>
    </div>
  );
}
