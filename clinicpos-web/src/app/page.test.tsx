import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import Home from "./page";

describe("Patient page", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("renders page, creates patient, and shows patient in list", async () => {
    const createdPatient = {
      id: "a2db32e2-5adb-4c2e-a163-c7f452c172b7",
      fullName: "Jane Doe",
      phoneNumber: "+1-555-0100",
      createdAtUtc: new Date().toISOString()
    };

    const fetchMock = vi
      .spyOn(globalThis, "fetch")
      .mockResolvedValueOnce({
        ok: true,
        status: 201,
        json: async () => createdPatient
      } as Response)
      .mockResolvedValueOnce({
        ok: true,
        status: 200,
        json: async () => [createdPatient]
      } as Response);

    render(<Home />);

    fireEvent.change(screen.getByPlaceholderText("Full name"), {
      target: { value: "Jane Doe" }
    });
    fireEvent.change(screen.getByPlaceholderText("Phone number"), {
      target: { value: "+1-555-0100" }
    });

    fireEvent.click(screen.getByRole("button", { name: "Create Patient" }));

    expect(await screen.findByText("Jane Doe")).toBeInTheDocument();

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(2);
    });

    const firstCall = fetchMock.mock.calls[0];
    expect(firstCall[0]).toBe("http://localhost:5153/patients");
    expect(firstCall[1]).toMatchObject({
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-Tenant-Id": "11111111-1111-1111-1111-111111111111"
      }
    });
  });
});
