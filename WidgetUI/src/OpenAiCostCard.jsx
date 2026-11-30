import React from 'react';
import { ArrowUpRight, Receipt } from 'lucide-react';
import './openAiCostCard.css';

const dollars = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' });
const money = value => dollars.format(value);

export function OpenAiCostCard({ snapshot, onAction, native }) {
  const hasSpend = snapshot.status === 'ready' && Number.isFinite(snapshot.spent);
  const hasLimit = hasSpend && Number.isFinite(snapshot.limit);
  const { spent, limit } = snapshot;
  const percent = hasLimit
    ? limit === 0 ? (spent > 0 ? 100 : 0) : Math.max(0, Math.min(100, spent / limit * 100))
    : 0;
  const page = hasSpend ? 'billing' : 'usage';
  const linkText = hasSpend ? '결제 페이지' : 'OpenAI 사용량 보기';

  return <article className="provider openai-cost" aria-labelledby="openai-cost-title">
    <div className="provider-head"><h2 className="provider-brand" id="openai-cost-title">
      <span className="provider-symbol"><Receipt size={13} aria-hidden="true" /></span>OpenAI API 비용
    </h2></div>
    <div aria-live="polite" aria-busy={snapshot.refreshing || undefined}>
      {hasSpend ? <>
        <div className="quota-title" title="UTC 달력 월 · OpenAI 조직 전체">
          <span>이번 달 사용액{hasLimit && ' / 월 지출 한도'}</span><span className="tiny-caption">USD</span>
        </div>
        <div className="openai-cost-values">
          <strong>{money(spent)}</strong>
          {hasLimit && <span className="openai-cost-limit"><span aria-hidden="true">/</span> {money(limit)}</span>}
        </div>
        {hasLimit && <>
          <div className="meter" role="progressbar" aria-label="월 지출 한도 사용률" aria-valuemin={0} aria-valuemax={100}
            aria-valuenow={Math.round(percent)} aria-valuetext={money(spent) + ' / ' + money(limit)}>
            <div className="meter-fill" style={{ width: percent + '%' }} />
          </div>
          <div className="openai-cost-remaining"><span>월 한도까지</span><strong>{money(Math.max(0, limit - spent))}</strong></div>
        </>}
      </> : snapshot.status === 'loading' ? <p className="openai-cost-note">이번 달 사용액 조회 중</p> : <>
        <p className="openai-cost-status">{snapshot.status === 'unavailable' ? '사용액을 불러오지 못했어요' : '조회 권한 필요'}</p>
        <p className="openai-cost-note">{snapshot.status === 'unavailable' ? '네트워크와 조직 Admin API 키 권한을 확인해주세요.' : '조직 Admin API 키가 필요해요.'}</p>
      </>}
    </div>
    <div className="card-foot openai-cost-actions">
      {native && <button className="openai-cost-action" onClick={() => onAction('configureOpenAiCosts')}
        aria-label="OpenAI API 조회 키 설정">{snapshot.hasKey ? '키 관리' : '키 설정'}</button>}
      {native ? <button className="openai-cost-action openai-cost-link" onClick={() => onAction(hasSpend ? 'openOpenAiBilling' : 'openOpenAiUsage')}>
        {linkText}<ArrowUpRight size={11} aria-hidden="true" />
      </button> : <a className="openai-cost-action openai-cost-link" href={'https://platform.openai.com/settings/organization/' + page}
        target="_blank" rel="noreferrer">{linkText}<ArrowUpRight size={11} aria-hidden="true" /></a>}
    </div>
  </article>;
}
