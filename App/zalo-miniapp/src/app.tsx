import React from "react";
import { createRoot } from "react-dom/client";
import "zmp-ui/zaui.css";
import "./css/app.css";
import App from "./components/App";
import appConfig from "../app-config.json";

if (!window.APP_CONFIG) {
  window.APP_CONFIG = appConfig;
}

createRoot(document.getElementById("app")!).render(<App />);
