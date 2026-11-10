export class MindInputError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'MindInputError';
  }
}
