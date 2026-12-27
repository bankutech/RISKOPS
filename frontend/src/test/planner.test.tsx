import { beforeEach, describe, expect, it } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { Planner } from '../pages/Planner';

describe('Planner sandbox', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('loads industry presets, ranks risks, updates open budget, simulates mitigation, and persists locally', async () => {
    const user = userEvent.setup();
    const { unmount } = render(
      <MemoryRouter>
        <Planner />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole('button', { name: 'Startup Ops' }));
    expect(screen.getByText('Exposure Reduction')).toBeVisible();

    await user.type(screen.getByLabelText(/Risk \*/i), 'Power outage');
    await user.type(screen.getByLabelText(/Next action \*/i), 'Test backup generator');
    const costInput = screen.getByLabelText(/Cost \(USD\)/i);
    await user.clear(costInput);
    await user.type(costInput, '125');
    await user.click(screen.getByRole('button', { name: /Add risk/i }));

    expect(screen.getAllByRole('heading', { level: 3 })[2]).toHaveTextContent('Power outage');

    await user.click(screen.getAllByRole('button', { name: 'Edit' })[2]);
    await user.selectOptions(screen.getByLabelText(/Impact \(1–5\)/i), '5');
    await user.click(screen.getByRole('button', { name: /Save changes/i }));

    expect(screen.getAllByRole('heading', { level: 3 })[1]).toHaveTextContent('Power outage');
    const budgetCard = screen.getByText('Open Action Budget (USD)').closest('.kpi-card') as HTMLElement;
    expect(within(budgetCard).getByText('$125.00')).toBeVisible();

    // Toggle mitigation simulation
    await user.click(screen.getByRole('button', { name: 'Simulate Mitigation' }));
    expect(screen.getByRole('button', { name: 'Showing Post-Mitigation' })).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Showing Post-Mitigation' }));

    await user.click(screen.getAllByRole('button', { name: 'Mark done' })[1]);
    expect(within(budgetCard).getByText('$0.00')).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Reopen' }));
    expect(within(budgetCard).getByText('$125.00')).toBeVisible();

    unmount();
    render(
      <MemoryRouter>
        <Planner />
      </MemoryRouter>,
    );
    expect(screen.getByText('Power outage')).toBeVisible();
  });

  it('filters action plan when clicking a cell in the 5x5 matrix', async () => {
    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <Planner />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole('button', { name: 'Manufacturing' }));
    await user.click(screen.getByRole('button', { name: /Likelihood 4, Severity 5/i }));
    expect(screen.getByText(/Filtered to L4 × I5/i)).toBeVisible();
    expect(screen.getByText('Switchgear feeder thermal hotspot')).toBeVisible();
    expect(screen.queryByText('Stamping press LOTO audit gap')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Clear Filter/i }));
    expect(screen.getByText('Stamping press LOTO audit gap')).toBeVisible();
  });

  it('removes a risk using the accessible modal dialog without window.confirm', async () => {
    const user = userEvent.setup();
    render(
      <MemoryRouter>
        <Planner />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole('button', { name: 'Cold Chain' }));
    await user.click(screen.getAllByRole('button', { name: 'Remove' })[0]);

    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText(/Ammonia detector calibration overdue/i)).toBeVisible();
    await user.click(within(dialog).getByRole('button', { name: 'Remove' }));

    expect(screen.queryByText('Ammonia detector calibration overdue')).not.toBeInTheDocument();
  });
});
