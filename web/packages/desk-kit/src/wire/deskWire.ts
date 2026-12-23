export type Refined<
  Message,
  Narrowed extends { [Field in keyof Narrowed]: Field extends keyof Message ? Message[Field] : never },
> = Omit<Message, keyof Narrowed> & Narrowed;

export type HubArguments<Methods, Method extends keyof Methods> = Methods[Method] extends (
  ...args: infer Arguments
) => unknown
  ? Arguments
  : never;

export type HubResult<Methods, Method extends keyof Methods> = Methods[Method] extends (
  ...args: never[]
) => infer Result
  ? Result
  : never;
