import { act } from "@testing-library/react";

const turnsWithoutChangeOnceSettled = 5;

export async function screenSettled(): Promise<void> {
  let shown = document.body.innerHTML;
  let turnsWithoutChange = 0;
  while (turnsWithoutChange < turnsWithoutChangeOnceSettled) {
    await act(async () => {
      await new Promise((resolve) => setTimeout(resolve));
    });
    turnsWithoutChange = document.body.innerHTML === shown ? turnsWithoutChange + 1 : 0;
    shown = document.body.innerHTML;
  }
}
