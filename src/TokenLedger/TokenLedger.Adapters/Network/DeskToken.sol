pragma solidity ^0.8.24;

import {ERC20} from "@openzeppelin/contracts/token/ERC20/ERC20.sol";
import {Ownable} from "@openzeppelin/contracts/access/Ownable.sol";

contract DeskToken is ERC20, Ownable {
    struct Movement {
        bytes32 id;
        address from;
        address to;
        uint256 amount;
    }

    mapping(bytes32 id => bool) public isRecorded;

    event MovementRecorded(bytes32 indexed id);

    constructor() ERC20("Simulated Desk Dollar", "SIMUSD") Ownable(msg.sender) {}

    function decimals() public pure override returns (uint8) {
        return 6;
    }

    function record(Movement[] calldata movements) external onlyOwner {
        for (uint256 index = 0; index < movements.length; index++) {
            Movement calldata movement = movements[index];
            if (isRecorded[movement.id]) {
                continue;
            }

            isRecorded[movement.id] = true;
            _update(movement.from, movement.to, movement.amount);
            emit MovementRecorded(movement.id);
        }
    }

    function balancesOf(address[] calldata accounts) external view returns (uint256[] memory balances) {
        balances = new uint256[](accounts.length);
        for (uint256 index = 0; index < accounts.length; index++) {
            balances[index] = balanceOf(accounts[index]);
        }
    }
}
