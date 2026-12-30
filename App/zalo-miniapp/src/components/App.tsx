import { App as ZaloApp, SnackbarProvider, ZMPRouter } from "zmp-ui";
import Layout from "./Layout";

export default function App() {
  return (
    <ZaloApp>
      <SnackbarProvider>
        <ZMPRouter>
          <Layout />
        </ZMPRouter>
      </SnackbarProvider>
    </ZaloApp>
  );
}
