"use client";

import { FormEvent, useMemo, useState } from "react";

type Patient = {
  id: string;
  fullName: string;
  phoneNumber: string;
  createdAtUtc: string;
};

const apiBase = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5153";

export default function Home() {
  const [tenantId, setTenantId] = useState("11111111-1111-1111-1111-111111111111");
  const [fullName, setFullName] = useState("");
  const [phoneNumber, setPhoneNumber] = useState("");
  const [patients, setPatients] = useState<Patient[]>([]);
  const [message, setMessage] = useState("");
  const canSubmit = useMemo(() => !!tenantId && !!fullName && !!phoneNumber, [tenantId, fullName, phoneNumber]);

  async function loadPatients() {
    setMessage("");
    const response = await fetch(`${apiBase}/patients`, {
      headers: {
        "X-Tenant-Id": tenantId
      }
    });

    if (!response.ok) {
      setMessage("Failed to load patients.");
      return;
    }

    const data = (await response.json()) as Patient[];
    setPatients(data);
  }

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setMessage("");

    const response = await fetch(`${apiBase}/patients`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-Tenant-Id": tenantId
      },
      body: JSON.stringify({ fullName, phoneNumber })
    });

    if (!response.ok) {
      const errorPayload = (await response.json().catch(() => ({}))) as { error?: string };
      setMessage(errorPayload.error ?? "Create failed.");
      return;
    }

    setFullName("");
    setPhoneNumber("");
    setMessage("Patient created.");
    await loadPatients();
  }

  return (
    <main style={{ maxWidth: 720, margin: "32px auto", padding: 16 }}>
      <h1 style={{ marginBottom: 16 }}>Clinic POS Tenant Slice</h1>

      <form onSubmit={onSubmit} style={{ display: "grid", gap: 12, marginBottom: 16 }}>
        <input
          placeholder="Tenant Id (GUID)"
          value={tenantId}
          onChange={(e) => setTenantId(e.target.value)}
        />
        <input
          placeholder="Full name"
          value={fullName}
          onChange={(e) => setFullName(e.target.value)}
        />
        <input
          placeholder="Phone number"
          value={phoneNumber}
          onChange={(e) => setPhoneNumber(e.target.value)}
        />
        <button type="submit" disabled={!canSubmit}>Create Patient</button>
      </form>

      <div style={{ display: "flex", gap: 8, marginBottom: 12 }}>
        <button onClick={loadPatients}>Refresh Patients</button>
      </div>

      {message && <p style={{ marginBottom: 12 }}>{message}</p>}

      <ul style={{ display: "grid", gap: 8 }}>
        {patients.map((patient) => (
          <li key={patient.id} style={{ border: "1px solid #ccc", padding: 10 }}>
            <strong>{patient.fullName}</strong>
            <div>{patient.phoneNumber}</div>
            <small>{new Date(patient.createdAtUtc).toLocaleString()}</small>
          </li>
        ))}
      </ul>
    </main>
  );
}
