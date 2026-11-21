import { useEffect, useRef, useState } from "react";
import ReactMarkdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { askAgent, getHealth, type AgentReply, type ChatTurn, type Health, type LlmSettings } from "./api";
import { initialSettings, ModelPicker } from "./ModelPicker";
import { Steps } from "./Steps";

// The five questions from the proposal, plus two that exercise the other tools.
const SUGGESTIONS = [
  "Which machines have been idle the most?",
  "Which machines are overloaded and become bottlenecks?",
  "Are there any machines that are consistently idle across more than 5 experiments?",
  "Which machines have the lowest throughput across experiments?",
  "At which processing stage are the largest number of machines idle?",
  "Which experiments include test wafers, and how did their makespan compare?",
  "In experiment 12-24-0-1417, what was the bottleneck during the first 2000 minutes?",
];

interface Message {
  role: "user" | "assistant";
  content: string;
  reply?: AgentReply;
  error?: boolean;
}

export default function App() {
  const [messages, setMessages] = useState<Message[]>([]);
  const [input, setInput] = useState("");
  const [busy, setBusy] = useState(false);
  const [health, setHealth] = useState<Health | null>(null);
  const [healthError, setHealthError] = useState<string | null>(null);
  const [settings, setSettings] = useState<LlmSettings | null>(null);
  const bottom = useRef<HTMLDivElement>(null);
  const abort = useRef<AbortController | null>(null);

  useEffect(() => {
    getHealth().then(
      (h) => {
        setHealth(h);
        setSettings(initialSettings(h));
      },
      (e: Error) => setHealthError(e.message),
    );
  }, []);

  useEffect(() => {
    bottom.current?.scrollIntoView({ behavior: "smooth", block: "end" });
  }, [messages, busy]);

  async function send(text: string) {
    const question = text.trim();
    if (!question || busy || !settings) return;
    const next: Message[] = [...messages, { role: "user", content: question }];
    setMessages(next);
    setInput("");
    setBusy(true);
    abort.current = new AbortController();

    // Send only the conversation text; tool traces stay on the client.
    const history: ChatTurn[] = next
      .filter((m) => !m.error)
      .map((m) => ({ role: m.role, content: m.content }));
    try {
      const reply = await askAgent(history, settings, abort.current.signal);
      setMessages([...next, { role: "assistant", content: reply.answer, reply }]);
    } catch (e) {
      const message = (e as Error).name === "AbortError" ? "Stopped." : (e as Error).message;
      setMessages([...next, { role: "assistant", content: message, error: true }]);
    } finally {
      setBusy(false);
      abort.current = null;
    }
  }

  const provider = health?.providers.find((p) => p.name === settings?.provider);
  const dbOk = health?.database.startsWith("ok") ?? false;

  return (
    <div className="app">
      <header className="topbar">
        <div className="brand">
          <span className="logo" aria-hidden>
            ▣
          </span>
          <div>
            <h1>MiniFab Agent</h1>
            <p className="muted small">Two-Stage Cascade Mini-Fab · CSE 412 Group 18</p>
          </div>
        </div>
        <div className="status">
          {healthError && <span className="badge bad">Backend offline</span>}
          {health && (
            <>
              <span className={`badge ${health.database.startsWith("ok") ? "good" : "bad"}`} title={health.database}>
                DB {health.database.startsWith("ok") ? "connected" : "error"}
              </span>
            </>
          )}
          {messages.length > 0 && (
            <button className="ghost" onClick={() => setMessages([])} disabled={busy}>
              New chat
            </button>
          )}
        </div>
      </header>

      {health && settings && (
        <div className="toolbar">
          <ModelPicker health={health} settings={settings} onChange={setSettings} disabled={busy} />
        </div>
      )}

      <main className="chat">
        {messages.length === 0 && (
          <section className="welcome">
            <h2>Ask about idle machines, bottlenecks and throughput</h2>
            <p className="muted">
              The agent picks a tool, queries PostgreSQL, verifies the result against the source records, and explains
              it. Open “How I got this” under any answer to see every query it ran.
            </p>
            {health && !dbOk && <p className="warning">Database problem: {health.database}</p>}
            {provider && !provider.apiKeyConfigured && (
              <p className="warning">
                The backend can't see {provider.apiKeyVariable}, so {provider.label} won't work. Pick another provider, or
                in the backend's terminal run "source ~/.bashrc" and restart "dotnet run".
              </p>
            )}
            <div className="suggestions">
              {SUGGESTIONS.map((s, i) => (
                <button key={s} className="suggestion" onClick={() => send(s)} disabled={busy}>
                  {i < 5 && <span className="q-no">Q{i + 1}</span>}
                  {s}
                </button>
              ))}
            </div>
          </section>
        )}

        {messages.map((m, i) =>
          m.role === "user" ? (
            <div key={i} className="msg user">
              {m.content}
            </div>
          ) : (
            <div key={i} className={`msg assistant ${m.error ? "error" : ""}`}>
              {m.error ? (
                <p>{m.content}</p>
              ) : (
                <div className="markdown">
                  <ReactMarkdown remarkPlugins={[remarkGfm]}>{m.content}</ReactMarkdown>
                </div>
              )}
              {m.reply && (
                <>
                  <div className="meta">
                    <span className={`badge ${m.reply.verified ? "good" : "warn"}`}>
                      {m.reply.verified ? "✓ Verified against source records" : "Not verified"}
                    </span>
                    <span className="muted small">
                      {m.reply.provider} · {m.reply.model}
                      {m.reply.reasoningEffort ? ` · reasoning ${m.reply.reasoningEffort}` : ""}
                    </span>
                  </div>
                  <Steps steps={m.reply.steps} />
                </>
              )}
            </div>
          ),
        )}

        {busy && (
          <div className="msg assistant thinking">
            <span className="dots" aria-hidden>
              <i />
              <i />
              <i />
            </span>
            Querying the database…
            <button className="link" onClick={() => abort.current?.abort()}>
              Stop
            </button>
          </div>
        )}
        <div ref={bottom} />
      </main>

      <form
        className="composer"
        onSubmit={(e) => {
          e.preventDefault();
          send(input);
        }}
      >
        <textarea
          value={input}
          onChange={(e) => setInput(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter" && !e.shiftKey) {
              e.preventDefault();
              send(input);
            }
          }}
          placeholder="Ask a question, e.g. Which machine was idle the most in experiment 6-0-0-235?"
          rows={2}
          disabled={busy}
        />
        <button type="submit" disabled={busy || !input.trim()}>
          Ask
        </button>
      </form>
    </div>
  );
}
