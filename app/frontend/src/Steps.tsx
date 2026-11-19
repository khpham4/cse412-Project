import { useState } from "react";
import type { AgentStep, Cell, TableResult } from "./api";

const TOOL_LABEL: Record<string, string> = {
  get_database_schema: "Read schema",
  search_experiments: "Search experiments",
  analyze_machine_performance: "Analyze machines",
  detect_bottlenecks: "Detect bottlenecks",
  verify_result: "Verify result",
};

/** The "how I got this" trail: every tool call, its inputs, SQL and rows. */
export function Steps({ steps }: { steps: AgentStep[] }) {
  const [open, setOpen] = useState(false);
  if (steps.length === 0) return null;
  return (
    <div className="steps">
      <button className="steps-toggle" onClick={() => setOpen(!open)} aria-expanded={open}>
        <span className="chevron">{open ? "▾" : "▸"}</span>
        How I got this · {steps.length} tool call{steps.length === 1 ? "" : "s"}
        <span className="steps-tools">{steps.map((s) => TOOL_LABEL[s.tool] ?? s.tool).join(" → ")}</span>
      </button>
      {open && (
        <ol className="step-list">
          {steps.map((step, i) => (
            <Step key={i} step={step} />
          ))}
        </ol>
      )}
    </div>
  );
}

function Step({ step }: { step: AgentStep }) {
  const [showSql, setShowSql] = useState(false);
  const args = Object.entries(step.arguments ?? {}).filter(([k]) => k !== "sql");
  return (
    <li className={`step ${step.error ? "step-error" : ""} ${step.tool === "verify_result" ? "step-verify" : ""}`}>
      <div className="step-head">
        <code className="tool-name">{step.tool}</code>
        <span className="muted">{step.elapsedMs} ms</span>
      </div>
      {args.length > 0 && (
        <div className="chips">
          {args.map(([k, v]) => (
            <span className="chip" key={k}>
              {k}: <b>{typeof v === "string" ? v : JSON.stringify(v)}</b>
            </span>
          ))}
        </div>
      )}
      {step.error && <p className="error-text">{step.error}</p>}
      {step.summary && <p className="step-summary">{step.summary}</p>}
      {step.table && step.table.rows.length > 0 && <ResultTable table={step.table} />}
      {step.sql && (
        <>
          <button className="link" onClick={() => setShowSql(!showSql)}>
            {showSql ? "Hide SQL" : "Show SQL"}
          </button>
          {showSql && <pre className="sql">{step.sql.trim()}</pre>}
        </>
      )}
    </li>
  );
}

const MAX_ROWS = 15;

export function ResultTable({ table }: { table: TableResult }) {
  const rows = table.rows.slice(0, MAX_ROWS);
  const hidden = table.rows.length - rows.length;
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr>
            {table.columns.map((c) => (
              <th key={c}>{c}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((row, i) => (
            <tr key={i}>
              {row.map((cell, j) => (
                <td key={j} className={typeof cell === "number" ? "num" : ""}>
                  {format(cell)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
      {(hidden > 0 || table.truncated) && (
        <p className="muted small">{hidden > 0 ? `${hidden} more row(s) not shown.` : "Result truncated."}</p>
      )}
    </div>
  );
}

function format(cell: Cell): string {
  if (cell === null) return "—";
  if (typeof cell === "number") return Number.isInteger(cell) ? String(cell) : String(+cell.toFixed(5));
  return String(cell);
}
