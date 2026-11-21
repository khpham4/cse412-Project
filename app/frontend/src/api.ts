// Shapes returned by the ASP.NET backend (camelCase JSON).

export type Cell = string | number | boolean | null;

export interface TableResult {
  columns: string[];
  rows: Cell[][];
  truncated: boolean;
}

export interface AgentStep {
  tool: string;
  arguments: Record<string, unknown> | null;
  summary: string | null;
  sql: string | null;
  table: TableResult | null;
  error: string | null;
  elapsedMs: number;
}

export interface AgentReply {
  answer: string;
  steps: AgentStep[];
  verified: boolean;
  provider: string;
  model: string;
  reasoningEffort: string | null;
}

export interface ModelOption {
  id: string;
  label: string;
}

export interface ProviderInfo {
  name: string;
  label: string;
  apiKeyVariable: string;
  apiKeyConfigured: boolean;
  defaultModel: string;
  reasoningEffort: string | null;
  models: ModelOption[];
}

export interface Health {
  database: string;
  defaultProvider: string;
  providers: ProviderInfo[];
}

/** What the engineer picked in the model menu; sent with every question. */
export interface LlmSettings {
  provider: string;
  model: string;
  reasoningEffort: string; // "" = provider default
}

export interface ChatTurn {
  role: "user" | "assistant";
  content: string;
}

export async function askAgent(messages: ChatTurn[], settings: LlmSettings, signal?: AbortSignal): Promise<AgentReply> {
  const res = await fetch("/api/chat", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      messages,
      provider: settings.provider,
      model: settings.model,
      reasoningEffort: settings.reasoningEffort || undefined,
    }),
    signal,
  });
  const body = await res.json().catch(() => null);
  if (!res.ok) throw new Error(body?.error ?? `Server returned ${res.status}`);
  return body as AgentReply;
}

export async function getHealth(): Promise<Health> {
  const res = await fetch("/api/health");
  if (!res.ok) throw new Error(`Server returned ${res.status}`);
  return res.json();
}
