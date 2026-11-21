import { useEffect, useState } from "react";
import type { Health, LlmSettings, ProviderInfo } from "./api";

const STORAGE_KEY = "minifab.llm.v2";
const CUSTOM = "__custom__";
const EFFORTS = [
  { value: "", label: "Default" },
  { value: "low", label: "Low" },
  { value: "medium", label: "Medium" },
  { value: "high", label: "High" },
  { value: "none", label: "Off" },
];

/** Starting settings: the last choice saved in this browser, if still valid, else the server default. */
export function initialSettings(health: Health): LlmSettings {
  const fallback = defaultsFor(health, health.defaultProvider);
  try {
    const saved = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? "null") as LlmSettings | null;
    if (saved && health.providers.some((p) => p.name === saved.provider) && saved.model) return saved;
  } catch {
    // storage blocked or corrupt: use the default
  }
  return fallback;
}

function defaultsFor(health: Health, providerName: string): LlmSettings {
  const p = health.providers.find((x) => x.name === providerName) ?? health.providers[0];
  return { provider: p.name, model: p.defaultModel, reasoningEffort: "" };
}

interface Props {
  health: Health;
  settings: LlmSettings;
  onChange: (s: LlmSettings) => void;
  disabled?: boolean;
}

/** Provider (Voyager / OpenRouter), model (presets or a custom id) and reasoning effort. */
export function ModelPicker({ health, settings, onChange, disabled }: Props) {
  const provider = health.providers.find((p) => p.name === settings.provider) ?? health.providers[0];
  const isPreset = provider.models.some((m) => m.id === settings.model);
  const [customMode, setCustomMode] = useState(!isPreset);
  const [customDraft, setCustomDraft] = useState(isPreset ? "" : settings.model);

  useEffect(() => {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(settings));
    } catch {
      // ignore: the choice just will not be remembered
    }
  }, [settings]);

  function switchProvider(name: string) {
    const next = health.providers.find((p) => p.name === name)!;
    // Keep the same model family (e.g. Qwen 3.8 27B) when it exists on the new provider.
    const label = provider.models.find((m) => m.id === settings.model)?.label;
    const same = next.models.find((m) => m.label === label);
    setCustomMode(false);
    setCustomDraft("");
    onChange({ ...settings, provider: name, model: same?.id ?? next.defaultModel });
  }

  function switchModel(value: string) {
    if (value === CUSTOM) {
      setCustomMode(true);
      setCustomDraft(isPreset ? "" : settings.model);
      return;
    }
    setCustomMode(false);
    onChange({ ...settings, model: value });
  }

  function commitCustom() {
    const id = customDraft.trim();
    if (id) onChange({ ...settings, model: id });
  }

  return (
    <div className="picker" aria-label="Language model">
      <label>
        <span>Provider</span>
        <select value={provider.name} onChange={(e) => switchProvider(e.target.value)} disabled={disabled}>
          {health.providers.map((p) => (
            <option key={p.name} value={p.name}>
              {p.label}
              {p.apiKeyConfigured ? "" : " (no key)"}
            </option>
          ))}
        </select>
      </label>
      <label>
        <span>Model</span>
        <select value={customMode ? CUSTOM : settings.model} onChange={(e) => switchModel(e.target.value)} disabled={disabled}>
          {provider.models.map((m) => (
            <option key={m.id} value={m.id}>
              {m.label}
            </option>
          ))}
          <option value={CUSTOM}>Custom model id…</option>
        </select>
      </label>
      {customMode && (
        <label className="custom">
          <span>Model id</span>
          <input
            value={customDraft}
            onChange={(e) => setCustomDraft(e.target.value)}
            onBlur={commitCustom}
            onKeyDown={(e) => e.key === "Enter" && commitCustom()}
            placeholder={provider.name === "voyager" ? "e.g. gpt-oss-120b" : "e.g. qwen/qwen3.8-flash"}
            disabled={disabled}
            spellCheck={false}
          />
        </label>
      )}
      <label>
        <span>Reasoning</span>
        <select
          value={settings.reasoningEffort}
          onChange={(e) => onChange({ ...settings, reasoningEffort: e.target.value })}
          disabled={disabled}
          title={`Default for ${provider.label}: ${provider.reasoningEffort ?? "off"}`}
        >
          {EFFORTS.map((x) => (
            <option key={x.value} value={x.value}>
              {x.label}
            </option>
          ))}
        </select>
      </label>
      {!provider.apiKeyConfigured && <KeyHint provider={provider} />}
    </div>
  );
}

function KeyHint({ provider }: { provider: ProviderInfo }) {
  return (
    <span className="badge bad" title={`export ${provider.apiKeyVariable}=... in ~/.bashrc, then restart the backend`}>
      No {provider.apiKeyVariable}
    </span>
  );
}
