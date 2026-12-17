import { showErrorDialog } from '../actions';
import { buildApiPath, request } from './http';

// Keep the current HETS screen and its filters in place while printing the report.
export const printReport = (path, { query, body } = {}) => async (dispatch) => {
  let frame;
  try {
    const response = await dispatch(request(buildApiPath(path), {
      method: body ? 'POST' : 'GET',
      querystring: { ...query, print: true },
      headers: body ? { Accept: 'text/html', 'Content-Type': 'application/json' } : { Accept: 'text/html' },
      body: body && JSON.stringify(body),
    }));
    if (response.getResponseHeader('Content-Type')?.split(';')[0] !== 'text/html') {
      throw new Error('The server could not provide a printable report.');
    }

    frame = document.createElement('iframe');
    frame.title = 'Printable report';
    frame.tabIndex = -1;
    frame.style.cssText = 'position:fixed; width:0; height:0; border:0;';
    frame.setAttribute('sandbox', 'allow-same-origin allow-modals');
    await new Promise((resolve, reject) => {
      frame.onload = resolve;
      frame.onerror = () => reject(new Error('The printable report could not be loaded.'));
      frame.srcdoc = response.responseText;
      document.body.appendChild(frame);
    });

    const reportWindow = frame.contentWindow;
    // Browsers use the top-level page title for the suggested PDF filename.
    const previousTitle = document.title;
    const reportTitle = frame.contentDocument.title;
    document.title = reportTitle;
    const finish = () => {
      if (document.title === reportTitle) document.title = previousTitle;
      frame.remove();
    };
    reportWindow.addEventListener('afterprint', finish, { once: true });
    try {
      reportWindow.focus();
      reportWindow.print();
    } catch (error) {
      finish();
      throw error;
    }
  } catch (error) {
    frame?.remove();
    dispatch(showErrorDialog(error));
  }
};
