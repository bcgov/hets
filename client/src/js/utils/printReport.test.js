import { vi } from 'vitest';

import { setupStore } from '../store';
import { closeErrorDialog, showErrorDialog } from '../actions';
import { HttpError } from './http';

const sendRequest = vi.fn();
vi.mock('./http', async (importOriginal) => ({
  ...(await importOriginal()),
  request: () => () => sendRequest(),
}));

const { printReport } = await import('./printReport');

test('shows an expired session as an API error with the log-in action', async () => {
  sendRequest.mockRejectedValue(new HttpError('failed', 'GET', '/api/rentalagreements/1/doc', 401, ''));
  const store = setupStore();
  store.dispatch(showErrorDialog(new Error('stale')));
  store.dispatch(closeErrorDialog());

  await store.dispatch(printReport('/rentalagreements/1/doc'));

  const { ui } = store.getState();
  expect(ui.appError).toBeNull();
  expect(ui.requests.error).toMatchObject({ status: 401, path: '/api/rentalagreements/1/doc' });
  expect(ui.showErrorDialog).toBe(true);
});

test('shows a non-HTML response as an application error', async () => {
  sendRequest.mockResolvedValue({ getResponseHeader: () => 'application/json' });
  const store = setupStore();

  await store.dispatch(printReport('/rentalagreements/1/doc'));

  expect(store.getState().ui.appError.message).toBe('The server could not provide a printable report.');
});
