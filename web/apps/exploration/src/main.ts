import { answerTheDesk } from "./answerTheDesk";
import { startViewer } from "./perspectiveViewer";
import "./exploration.css";

answerTheDesk(window, startViewer).catch(reportError);
